using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace LxFluentBar
{
    /// <summary>
    /// 通过 WASAPI 进程环回只采集洛雪音乐进程的音频，做 FFT 得到多段频谱。
    /// 采集失败时 Available=false，界面回退成占位动画。
    /// </summary>
    public sealed class AudioSpectrum : IDisposable
    {
        public const int BandCount = 14;

        private const int FftSize = 2048;
        private const int RingSize = 16384;

        private readonly object sync = new object();
        private readonly float[] levels = new float[BandCount];
        private readonly float[] ring = new float[RingSize];
        private readonly float[] fftRe = new float[FftSize];
        private readonly float[] fftIm = new float[FftSize];
        private readonly float[] window = new float[FftSize];
        private readonly double[] binLo = new double[BandCount];
        private readonly double[] binHi = new double[BandCount];

        private readonly float[] floatBuf = new float[65536];
        private readonly short[] shortBuf = new short[65536];

        private int ringPos;
        private int ringCount;
        private int sampleRate = 48000;

        private Thread thread;
        private volatile bool running;
        private volatile bool available;
        private volatile float gainDb;
        private int processFailures;
        private bool defaultFallback;

        public AudioSpectrum()
        {
            for (int i = 0; i < FftSize; i++)
                window[i] = (float)(0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (FftSize - 1)));
        }

        /// <summary>采集链路是否成功建立。</summary>
        public bool Available { get { return available; } }

        public void Start()
        {
            if (running) return;
            running = true;
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Name = "LxAudioSpectrum";
            thread.Start();
        }

        /// <summary>
        /// 按播放器音量做增益补偿，使频谱按「原歌曲 100% 音量」显示。
        /// </summary>
        public void SetVolume(int volume)
        {
            if (volume <= 2)
            {
                gainDb = 34f;
                return;
            }
            double gain = 20.0 * Math.Log10(100.0 / volume);
            if (gain < 0) gain = 0;
            if (gain > 34) gain = 34;
            gainDb = (float)gain;
        }

        /// <summary>把当前 14 段能量（0~1）复制到目标数组。</summary>
        public void CopyLevels(float[] dest)
        {
            if (dest == null) return;
            lock (sync)
            {
                int count = Math.Min(dest.Length, BandCount);
                for (int i = 0; i < count; i++) dest[i] = levels[i];
            }
        }

        public void Dispose()
        {
            running = false;
            Thread t = thread;
            thread = null;
            if (t != null)
            {
                try { t.Join(600); }
                catch { }
            }
        }

        // ---------------- 采集 ----------------

        private void Run()
        {
            while (running)
            {
                int pid = FindTargetPid();
                if (pid == 0)
                {
                    ClearLevels();
                    Thread.Sleep(1500);
                    continue;
                }

                bool ok = CaptureLoop(pid);
                if (!running) break;
                // 目标进程退出或采集失败时稍后重试
                Thread.Sleep(ok ? 800 : 1500);
            }
        }

        /// <summary>找到洛雪音乐主进程；Electron 子进程由进程树模式一并捕获。</summary>
        private static int FindTargetPid()
        {
            try
            {
                Process[] ps = Process.GetProcessesByName("lx-music-desktop");
                int best = 0;
                DateTime bestTime = DateTime.MaxValue;
                for (int i = 0; i < ps.Length; i++)
                {
                    try
                    {
                        DateTime t = ps[i].StartTime;
                        if (t < bestTime)
                        {
                            bestTime = t;
                            best = ps[i].Id;
                        }
                    }
                    catch { }
                    finally
                    {
                        ps[i].Dispose();
                    }
                }
                return best;
            }
            catch
            {
                return 0;
            }
        }

        private static bool IsPidAlive(int pid)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    return !p.HasExited;
                }
            }
            catch
            {
                return false;
            }
        }

        private void ClearLevels()
        {
            lock (sync)
            {
                ringPos = 0;
                ringCount = 0;
                for (int i = 0; i < BandCount; i++) levels[i] = 0f;
            }
        }

        private bool CaptureLoop(int pid)
        {
            IAudioClient client = null;
            IAudioCaptureClient capture = null;
            IntPtr mixFormat = IntPtr.Zero;
            bool started = false;

            try
            {
                bool processMode = false;
                if (!defaultFallback)
                {
                    client = ActivateProcessLoopback(pid);
                    if (client == null)
                    {
                        processFailures++;
                        if (processFailures >= 5) defaultFallback = true;
                        return false;
                    }
                    processFailures = 0;
                    processMode = true;
                }
                if (client == null)
                {
                    client = ActivateDefaultEndpoint();
                    if (client == null) return false;
                }

                WAVEFORMATEX wf;
                int hrInit;
                if (processMode)
                {
                    // 进程环回不支持 GetMixFormat，使用 16bit/44.1kHz/立体声并由引擎自动转换
                    wf = new WAVEFORMATEX();
                    wf.wFormatTag = 1;
                    wf.nChannels = 2;
                    wf.nSamplesPerSec = 44100;
                    wf.nBlockAlign = 4;
                    wf.nAvgBytesPerSec = 176400;
                    wf.wBitsPerSample = 16;

                    IntPtr fixedFormat = Marshal.AllocCoTaskMem(Marshal.SizeOf(typeof(WAVEFORMATEX)));
                    Marshal.StructureToPtr(wf, fixedFormat, false);
                    // LOOPBACK | AUTOCONVERTPCM
                    hrInit = client.Initialize(0, unchecked((int)0x80020000), 1000000, 0, fixedFormat, IntPtr.Zero);
                    Marshal.FreeCoTaskMem(fixedFormat);
                }
                else
                {
                    if (client.GetMixFormat(out mixFormat) != 0 || mixFormat == IntPtr.Zero) return false;
                    wf = (WAVEFORMATEX)Marshal.PtrToStructure(mixFormat, typeof(WAVEFORMATEX));
                    // 共享模式 + LOOPBACK，缓冲 100ms
                    hrInit = client.Initialize(0, 0x00020000, 1000000, 0, mixFormat, IntPtr.Zero);
                }

                int channels = wf.nChannels;
                if (channels < 1) channels = 2;
                sampleRate = (int)wf.nSamplesPerSec;
                if (sampleRate <= 0) sampleRate = 48000;

                bool isFloat = wf.wFormatTag == 3 || (wf.wFormatTag == 0xFFFE && wf.wBitsPerSample == 32);
                if (!isFloat && wf.wBitsPerSample != 16) return false;

                if (hrInit != 0) return false;

                Guid capIid = typeof(IAudioCaptureClient).GUID;
                IntPtr pCapture;
                if (client.GetService(ref capIid, out pCapture) != 0 || pCapture == IntPtr.Zero) return false;
                capture = (IAudioCaptureClient)Marshal.GetObjectForIUnknown(pCapture);
                Marshal.Release(pCapture);

                double binWidth = sampleRate / (double)FftSize;
                for (int i = 0; i < BandCount; i++)
                {
                    double lo = 80.0 * Math.Pow(16000.0 / 80.0, i / (double)BandCount);
                    double hi = 80.0 * Math.Pow(16000.0 / 80.0, (i + 1) / (double)BandCount);
                    binLo[i] = lo / binWidth;
                    binHi[i] = hi / binWidth;
                }

                if (client.Start() != 0) return false;
                started = true;
                available = true;

                int lastAnalyze = Environment.TickCount;
                int lastPidCheck = lastAnalyze;

                while (running)
                {
                    uint packet;
                    if (capture.GetNextPacketSize(out packet) != 0) break;

                    int processed = 0;
                    int guard = 0;
                    while (packet > 0 && guard++ < 64)
                    {
                        IntPtr data;
                        uint frames;
                        uint flags;
                        ulong devicePos;
                        ulong qpcPos;
                        if (capture.GetBuffer(out data, out frames, out flags, out devicePos, out qpcPos) != 0) break;

                        if (data != IntPtr.Zero && frames > 0 && (flags & 2) == 0)
                        {
                            Append(data, (int)frames, channels, isFloat);
                            processed++;
                        }
                        capture.ReleaseBuffer(frames);

                        if (capture.GetNextPacketSize(out packet) != 0) break;
                    }

                    if (processed == 0) Thread.Sleep(10);

                    int now = Environment.TickCount;
                    if (unchecked(now - lastPidCheck) >= 1000)
                    {
                        lastPidCheck = now;
                        if (!IsPidAlive(pid)) break;
                    }

                    if (unchecked(now - lastAnalyze) >= 45)
                    {
                        lastAnalyze = now;
                        Analyze();
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                available = false;
                try { if (client != null && started) client.Stop(); }
                catch { }
                if (mixFormat != IntPtr.Zero) Marshal.FreeCoTaskMem(mixFormat);
                if (capture != null) Marshal.ReleaseComObject(capture);
                if (client != null) Marshal.ReleaseComObject(client);

                lock (sync)
                {
                    ringPos = 0;
                    ringCount = 0;
                    for (int i = 0; i < BandCount; i++) levels[i] = 0f;
                }
            }
        }

        /// <summary>为洛雪进程（含子进程树）激活进程环回音频客户端。</summary>
        private static IAudioClient ActivateProcessLoopback(int pid)
        {
            AUDIOCLIENT_ACTIVATION_PARAMS data = new AUDIOCLIENT_ACTIVATION_PARAMS();
            data.ActivationType = 1;      // AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK
            data.TargetProcessId = pid;
            data.ProcessLoopbackMode = 0; // PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE

            ActivationHandler handler = new ActivationHandler();
            IntPtr pData = IntPtr.Zero;
            IntPtr pHandler = IntPtr.Zero;
            IntPtr pOperation = IntPtr.Zero;

            try
            {
                int size = Marshal.SizeOf(typeof(AUDIOCLIENT_ACTIVATION_PARAMS));
                pData = Marshal.AllocCoTaskMem(size);
                Marshal.StructureToPtr(data, pData, false);

                PROPVARIANT pv = new PROPVARIANT();
                pv.vt = 65; // VT_BLOB
                pv.blobSize = (uint)size;
                pv.blobData = pData;

                Guid iid = typeof(IAudioClient).GUID;
                pHandler = Marshal.GetComInterfaceForObject(handler,
                    typeof(IActivateAudioInterfaceCompletionHandler));
                ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iid, ref pv, pHandler, out pOperation);

                if (!handler.done.Wait(4000)) return null;
                if (handler.hresult != 0 || handler.client == null) return null;

                IAudioClient client = handler.client;
                handler.client = null;
                return client;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (pOperation != IntPtr.Zero) Marshal.Release(pOperation);
                if (pHandler != IntPtr.Zero) Marshal.Release(pHandler);
                if (pData != IntPtr.Zero) Marshal.FreeCoTaskMem(pData);
                if (handler.client != null) Marshal.ReleaseComObject(handler.client);
            }
        }

        /// <summary>回退方案：采集默认输出设备的整条混音。</summary>
        private static IAudioClient ActivateDefaultEndpoint()
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device == null) return null;

                Guid iid = typeof(IAudioClient).GUID;
                IntPtr pClient;
                if (device.Activate(ref iid, 23, IntPtr.Zero, out pClient) != 0 || pClient == IntPtr.Zero) return null;
                IAudioClient client = (IAudioClient)Marshal.GetObjectForIUnknown(pClient);
                Marshal.Release(pClient);
                return client;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (device != null) Marshal.ReleaseComObject(device);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }
        }

        [ComImport]
        [ComVisible(true)]
        [Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAgileObject
        {
        }

        [ComVisible(true)]
        private sealed class ActivationHandler : IActivateAudioInterfaceCompletionHandler, IAgileObject
        {
            public readonly ManualResetEventSlim done = new ManualResetEventSlim(false);
            public int hresult = -1;
            public IAudioClient client;

            public int ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation)
            {
                IntPtr pUnk = IntPtr.Zero;
                try
                {
                    int result;
                    if (operation == null || operation.GetActivationResult(out result, out pUnk) != 0)
                    {
                        hresult = -1;
                    }
                    else
                    {
                        hresult = result;
                        if (result == 0 && pUnk != IntPtr.Zero)
                            client = (IAudioClient)Marshal.GetObjectForIUnknown(pUnk);
                    }
                }
                catch
                {
                    hresult = -1;
                }
                finally
                {
                    if (pUnk != IntPtr.Zero) Marshal.Release(pUnk);
                    try { done.Set(); }
                    catch { }
                }
                return 0;
            }
        }

        private void Append(IntPtr data, int frames, int channels, bool isFloat)
        {
            int count = frames * channels;
            if (count <= 0 || count > floatBuf.Length) return;

            if (isFloat)
            {
                Marshal.Copy(data, floatBuf, 0, count);
            }
            else
            {
                Marshal.Copy(data, shortBuf, 0, count);
                for (int i = 0; i < count; i++) floatBuf[i] = shortBuf[i] / 32768f;
            }

            lock (sync)
            {
                for (int f = 0; f < frames; f++)
                {
                    float sum = 0f;
                    int baseIndex = f * channels;
                    for (int c = 0; c < channels; c++) sum += floatBuf[baseIndex + c];
                    ring[ringPos] = sum / channels;
                    ringPos++;
                    if (ringPos >= RingSize) ringPos = 0;
                    if (ringCount < RingSize) ringCount++;
                }
            }
        }

        private void Analyze()
        {
            const int n = FftSize;
            lock (sync)
            {
                int start = ringPos - n;
                if (start < 0) start += RingSize;
                int valid = ringCount < n ? ringCount : n;
                int pad = n - valid;

                for (int i = 0; i < n; i++)
                {
                    float s = 0f;
                    if (i >= pad)
                    {
                        int idx = start + i;
                        if (idx >= RingSize) idx -= RingSize;
                        s = ring[idx];
                    }
                    fftRe[i] = s * window[i];
                    fftIm[i] = 0f;
                }
            }

            Fft(fftRe, fftIm, n);

            lock (sync)
            {
                for (int b = 0; b < BandCount; b++)
                {
                    int lo = (int)Math.Floor(binLo[b]);
                    if (lo < 1) lo = 1;
                    int hi = (int)Math.Ceiling(binHi[b]);
                    if (hi <= lo) hi = lo + 1;
                    if (hi > n / 2) hi = n / 2;

                    double sum = 0;
                    for (int k = lo; k < hi; k++)
                    {
                        double re = fftRe[k];
                        double im = fftIm[k];
                        double mag = Math.Sqrt(re * re + im * im) * 2.0 / n;
                        sum += mag * mag;
                    }

                    double rms = Math.Sqrt(sum / Math.Max(1, hi - lo));
                    double db = 20.0 * Math.Log10(rms + 1e-7) + gainDb;
                    double v = (db + 60.0) / 55.0;
                    if (v < 0) v = 0;
                    if (v > 1) v = 1;
                    v = Math.Pow(v, 0.85);

                    float target = (float)v;
                    float cur = levels[b];
                    levels[b] = cur + (target - cur) * (target > cur ? 0.55f : 0.12f);
                }
            }
        }

        private static void Fft(float[] re, float[] im, int n)
        {
            int j = 0;
            for (int i = 1; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j &= ~bit;
                j |= bit;
                if (i < j)
                {
                    float t = re[i]; re[i] = re[j]; re[j] = t;
                    t = im[i]; im[i] = im[j]; im[j] = t;
                }
            }

            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2.0 * Math.PI / len;
                float wRe = (float)Math.Cos(ang);
                float wIm = (float)Math.Sin(ang);
                int half = len >> 1;

                for (int i = 0; i < n; i += len)
                {
                    float curRe = 1f;
                    float curIm = 0f;
                    for (int k = 0; k < half; k++)
                    {
                        int u = i + k;
                        int v = i + k + half;
                        float vr = re[v] * curRe - im[v] * curIm;
                        float vi = re[v] * curIm + im[v] * curRe;
                        re[v] = re[u] - vr;
                        im[v] = im[u] - vi;
                        re[u] += vr;
                        im[u] += vi;

                        float nextRe = curRe * wRe - curIm * wIm;
                        curIm = curRe * wIm + curIm * wRe;
                        curRe = nextRe;
                    }
                }
            }
        }

        // ---------------- WASAPI 互操作 ----------------

        [StructLayout(LayoutKind.Sequential)]
        private struct AUDIOCLIENT_ACTIVATION_PARAMS
        {
            public int ActivationType;
            public int TargetProcessId;
            public int ProcessLoopbackMode;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPVARIANT
        {
            public ushort vt;
            public ushort reserved1;
            public ushort reserved2;
            public ushort reserved3;
            public uint blobSize;
            public IntPtr blobData;
        }

        [DllImport("Mmdevapi.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void ActivateAudioInterfaceAsync(
            [MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath,
            ref Guid riid,
            ref PROPVARIANT activationParams,
            IntPtr completionHandler,
            out IntPtr operation);

        [ComImport]
        [ComVisible(true)]
        [Guid("41D949AB-9862-444A-80F6-C261334DA5EB")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IActivateAudioInterfaceCompletionHandler
        {
            [PreserveSig]
            int ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation);
        }

        [ComImport]
        [ComVisible(true)]
        [Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IActivateAudioInterfaceAsyncOperation
        {
            [PreserveSig]
            int GetActivationResult(out int activateResult, out IntPtr activatedInterface);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject
        {
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            int RegisterEndpointNotificationCallback(IntPtr client);
            int UnregisterEndpointNotificationCallback(IntPtr client);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, out IntPtr iface);
            int OpenPropertyStore(int access, out IntPtr properties);
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            int GetState(out int state);
        }

        [ComImport]
        [Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity,
                IntPtr format, IntPtr audioSessionGuid);
            int GetBufferSize(out uint frames);
            int GetStreamLatency(out long latency);
            int GetCurrentPadding(out uint padding);
            int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closestMatch);
            int GetMixFormat(out IntPtr format);
            int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
            int Start();
            int Stop();
            int Reset();
            int SetEventHandle(IntPtr handle);
            int GetService(ref Guid iid, out IntPtr service);
        }

        [ComImport]
        [Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioCaptureClient
        {
            int GetBuffer(out IntPtr data, out uint frames, out uint flags,
                out ulong devicePosition, out ulong qpcPosition);
            int ReleaseBuffer(uint frames);
            int GetNextPacketSize(out uint frames);
        }
    }
}
