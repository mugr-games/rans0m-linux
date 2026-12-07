using System.Diagnostics;
using System.Text;
using Avalonia.Threading;
using System.Reflection;
using System.Runtime.InteropServices;

namespace rans0m
{
    /// <summary>
    /// Minimal OpenAL binding (openal-soft, which plays through PipeWire/PulseAudio/ALSA).
    /// Replaces NAudio's WaveOut, which only exists on Windows.
    /// </summary>
    internal static class AL
    {
        private const string Lib = "openal";

        public const int AL_BUFFER = 0x1009, AL_LOOPING = 0x1007, AL_SOURCE_STATE = 0x1010;
        public const int AL_INITIAL = 0x1011, AL_PLAYING = 0x1012, AL_PAUSED = 0x1013, AL_STOPPED = 0x1014;
        public const int AL_FORMAT_MONO8 = 0x1100, AL_FORMAT_MONO16 = 0x1101, AL_FORMAT_STEREO8 = 0x1102, AL_FORMAT_STEREO16 = 0x1103;

        private static bool _resolverSet;

        /// <summary>
        /// Must run before the first OpenAL call (only one resolver is allowed per assembly)
        /// </summary>
        public static void Init()
        {
            if (_resolverSet) return;
            _resolverSet = true;
            NativeLibrary.SetDllImportResolver(typeof(AL).Assembly, Resolve);
        }

        private static IntPtr Resolve(string name, Assembly asm, DllImportSearchPath? path)
        {
            if (name != Lib) return IntPtr.Zero;
            string[] candidates = OperatingSystem.IsWindows()
                ? new[] { "soft_oal.dll", "OpenAL32.dll" }
                : OperatingSystem.IsMacOS()
                    ? new[] { "libopenal.1.dylib", "/System/Library/Frameworks/OpenAL.framework/OpenAL" }
                    : new[] { "libopenal.so.1", "libopenal.so" };
            foreach (string c in candidates)
                if (NativeLibrary.TryLoad(c, asm, path, out IntPtr h)) return h;
            return IntPtr.Zero;
        }

        [DllImport(Lib)] public static extern IntPtr alcOpenDevice(string? name);
        [DllImport(Lib)] public static extern IntPtr alcCreateContext(IntPtr device, IntPtr attrs);
        [DllImport(Lib)] public static extern byte alcMakeContextCurrent(IntPtr context);
        [DllImport(Lib)] public static extern void alGenBuffers(int n, out uint buffer);
        [DllImport(Lib)] public static extern void alBufferData(uint buffer, int format, IntPtr data, int size, int freq);
        [DllImport(Lib)] public static extern void alGenSources(int n, out uint source);
        [DllImport(Lib)] public static extern void alDeleteSources(int n, ref uint source);
        [DllImport(Lib)] public static extern void alSourcei(uint source, int param, int value);
        [DllImport(Lib)] public static extern void alGetSourcei(uint source, int param, out int value);
        [DllImport(Lib)] public static extern void alSourcePlay(uint source);
        [DllImport(Lib)] public static extern void alSourcePause(uint source);
        [DllImport(Lib)] public static extern void alSourceStop(uint source);
        [DllImport(Lib)] public static extern void alSourceRewind(uint source);
    }

    internal static class AudioEngine
    {
        public static readonly object Lock = new();
        private static bool _initTried;
        private static bool _available;
        private static readonly Dictionary<string, uint> _buffers = new();

        public static bool EnsureInit()
        {
            lock (Lock)
            {
                if (_initTried) return _available;
                _initTried = true;
                try
                {
                    AL.Init();
                    IntPtr dev = AL.alcOpenDevice(null);
                    if (dev == IntPtr.Zero) throw new Exception("no audio device");
                    IntPtr ctx = AL.alcCreateContext(dev, IntPtr.Zero);
                    if (ctx == IntPtr.Zero || AL.alcMakeContextCurrent(ctx) == 0) throw new Exception("no OpenAL context");
                    _available = true;
                }
                catch (Exception e)
                {
                    Log.Write($"OpenAL unavailable ({e.Message})");
                    _available = false;
                }
                return _available;
            }
        }

        /// <summary>
        /// Loads (once) a PCM .wav from the app's assets into an OpenAL buffer
        /// </summary>
        public static uint GetBuffer(string asset)
        {
            lock (Lock)
            {
                if (_buffers.TryGetValue(asset, out uint existing)) return existing;

                byte[] wav = Global.GetBytesFromResource(asset);
                (int format, int rate, int offset, int length) = ParseWav(wav);

                AL.alGenBuffers(1, out uint buffer);
                GCHandle h = GCHandle.Alloc(wav, GCHandleType.Pinned);
                try { AL.alBufferData(buffer, format, h.AddrOfPinnedObject() + offset, length, rate); }
                finally { h.Free(); }

                _buffers[asset] = buffer;
                return buffer;
            }
        }

        private static (int format, int rate, int offset, int length) ParseWav(byte[] b)
        {
            if (b.Length < 12 || b[0] != 'R' || b[1] != 'I' || b[2] != 'F' || b[3] != 'F')
                throw new InvalidDataException("not a RIFF file");

            int channels = 0, rate = 0, bits = 0, dataOffset = -1, dataLen = 0;
            int pos = 12;
            while (pos + 8 <= b.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(b, pos, 4);
                int size = BitConverter.ToInt32(b, pos + 4);
                int body = pos + 8;
                if (id == "fmt ")
                {
                    short fmt = BitConverter.ToInt16(b, body);
                    if (fmt != 1) throw new InvalidDataException("only PCM wav is supported");
                    channels = BitConverter.ToInt16(b, body + 2);
                    rate = BitConverter.ToInt32(b, body + 4);
                    bits = BitConverter.ToInt16(b, body + 14);
                }
                else if (id == "data")
                {
                    dataOffset = body;
                    dataLen = Math.Min(size, b.Length - body);
                    break;
                }
                pos = body + size + (size & 1);
            }

            if (dataOffset < 0) throw new InvalidDataException("no data chunk");
            int format = (channels, bits) switch
            {
                (1, 8) => AL.AL_FORMAT_MONO8,
                (1, 16) => AL.AL_FORMAT_MONO16,
                (2, 8) => AL.AL_FORMAT_STEREO8,
                (2, 16) => AL.AL_FORMAT_STEREO16,
                _ => throw new InvalidDataException($"unsupported wav: {channels}ch {bits}bit")
            };
            int frame = channels * bits / 8;
            dataLen -= dataLen % frame;
            return (format, rate, dataOffset, dataLen);
        }
    }

    /// <summary>
    /// One playing sound, whatever plays it
    /// </summary>
    internal interface IVoice
    {
        bool IsPlaying { get; }
        /// <summary>Stopped after reaching the end (or never started)</summary>
        bool IsFinished { get; }
        /// <summary>Starts, or resumes when paused; only changes looping when already playing</summary>
        void Start(bool loop);
        void Pause();
        void Rewind();
        void Dispose();
    }

    /// <summary>
    /// Picks how sounds are played: OpenAL when it's installed, otherwise the desktop's own
    /// command line player (paplay / pw-play / aplay / ffplay) on Linux, or MCI on Windows.
    /// RANS0M_AUDIO=openal|player|mci|none forces one.
    /// </summary>
    internal static class Audio
    {
        private static readonly object _lock = new();
        private static string? _backend;

        public static string Backend
        {
            get { lock (_lock) { return _backend ??= Pick(); } }
        }

        public static string Describe() => Backend switch
        {
            "player" => "player (" + ProcessVoice.Player + ")",
            _ => Backend,
        };

        private static string Pick()
        {
            string forced = (Environment.GetEnvironmentVariable("RANS0M_AUDIO") ?? "").Trim().ToLowerInvariant();
            string backend = forced switch
            {
                "none" => "none",
                "openal" => AudioEngine.EnsureInit() ? "openal" : "none",
                "player" => ProcessVoice.Player != null ? "player" : "none",
                "mci" => OperatingSystem.IsWindows() ? "mci" : "none",
                // Windows has no OpenAL of its own (an OpenAL32.dll left by some game is a gamble), MCI always works
                _ => OperatingSystem.IsWindows() ? "mci"
                    : AudioEngine.EnsureInit() ? "openal"
                    : ProcessVoice.Player != null ? "player"
                    : "none",
            };
            _backend = backend;
            Log.Write("audio backend: " + Describe());
            if (backend == "none")
                Log.Write("no sound: install 'openal' (Arch) / 'libopenal1' (Mint, Ubuntu) or 'pulseaudio-utils' / 'pipewire'");
            return backend;
        }

        public static IVoice? CreateVoice(string asset)
        {
            switch (Backend)
            {
                case "openal": return new OpenALVoice(asset);
                case "player": return new ProcessVoice(ExtractAsset(asset));
                case "mci": return new MciVoice(ExtractAsset(asset));
                default: return null;
            }
        }

        private static readonly Dictionary<string, string> _extracted = new();

        /// <summary>
        /// External players need a real file, so the embedded .wav gets copied to the cache dir once
        /// </summary>
        public static string ExtractAsset(string asset)
        {
            lock (_extracted)
            {
                if (_extracted.TryGetValue(asset, out string? path)) return path;

                byte[] bytes = Global.GetBytesFromResource(asset);
                string dir = Path.Combine(Paths.CacheDir, "sounds");
                Directory.CreateDirectory(dir);
                path = Path.Combine(dir, asset.Replace('/', '_').Replace('\\', '_'));
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists || fi.Length != bytes.Length) File.WriteAllBytes(path, bytes);

                _extracted[asset] = path;
                return path;
            }
        }
    }

    internal sealed class OpenALVoice : IVoice
    {
        private uint _source;
        private bool _disposed;

        public OpenALVoice(string asset)
        {
            uint buffer = AudioEngine.GetBuffer(asset);
            lock (AudioEngine.Lock)
            {
                AL.alGenSources(1, out _source);
                AL.alSourcei(_source, AL.AL_BUFFER, (int)buffer);
            }
        }

        private int State
        {
            get
            {
                lock (AudioEngine.Lock)
                {
                    if (_disposed) return AL.AL_STOPPED;
                    AL.alGetSourcei(_source, AL.AL_SOURCE_STATE, out int state);
                    return state;
                }
            }
        }

        public bool IsPlaying => State == AL.AL_PLAYING;
        public bool IsFinished => State == AL.AL_STOPPED;

        private void Do(Action<uint> action)
        {
            lock (AudioEngine.Lock) { if (!_disposed) action(_source); }
        }

        public void Start(bool loop) => Do(s =>
        {
            AL.alSourcei(s, AL.AL_LOOPING, loop ? 1 : 0);
            AL.alGetSourcei(s, AL.AL_SOURCE_STATE, out int state);
            if (state != AL.AL_PLAYING) AL.alSourcePlay(s);
        });

        public void Pause() => Do(AL.alSourcePause);
        public void Rewind() => Do(AL.alSourceRewind);

        public void Dispose()
        {
            lock (AudioEngine.Lock)
            {
                if (_disposed) return;
                AL.alSourceStop(_source);
                AL.alDeleteSources(1, ref _source);
                _disposed = true;
            }
        }
    }

    /// <summary>
    /// Plays through a command line player. Pausing freezes the player with SIGSTOP and resumes it
    /// with SIGCONT; looping starts it again whenever it exits.
    /// </summary>
    internal sealed class ProcessVoice : IVoice
    {
        private const int SIGCONT = 18, SIGSTOP = 19;
        [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
        private static extern int SysKill(int pid, int sig);

        private static readonly HashSet<Process> _live = new();
        private static bool _exitHooked;
        private static bool _searched;
        private static string? _player;

        /// <summary>
        /// paplay first: it works on both PulseAudio (Mint 21) and PipeWire (with pipewire-pulse)
        /// </summary>
        public static string? Player
        {
            get
            {
                lock (_live)
                {
                    if (_searched) return _player;
                    _searched = true;
                    if (OperatingSystem.IsWindows()) return null;
                    foreach (string p in new[] { "paplay", "pw-play", "aplay", "ffplay" })
                    {
                        if (Shell.Has(p)) { _player = p; break; }
                    }
                    return _player;
                }
            }
        }

        private static IEnumerable<string> Args(string file) => Player switch
        {
            "aplay" => new[] { "-q", file },
            "ffplay" => new[] { "-nodisp", "-autoexit", "-loglevel", "quiet", file },
            _ => new[] { file },
        };

        private readonly object _lock = new();
        private readonly string _file;
        private Process? _proc;
        private bool _paused, _loop, _disposed;

        public ProcessVoice(string file)
        {
            if (Player == null) throw new InvalidOperationException("no audio player found");
            _file = file;
            lock (_live)
            {
                if (!_exitHooked)
                {
                    _exitHooked = true;
                    AppDomain.CurrentDomain.ProcessExit += (_, _) => KillAll();
                }
            }
        }

        public static void KillAll()
        {
            Process[] procs;
            lock (_live) { procs = _live.ToArray(); _live.Clear(); }
            foreach (Process p in procs)
            {
                try { p.Kill(); } catch { }
            }
        }

        private static bool Alive(Process? p)
        {
            if (p == null) return false;
            try { return !p.HasExited; } catch { return false; }
        }

        public bool IsPlaying { get { lock (_lock) return Alive(_proc) && !_paused; } }
        public bool IsFinished { get { lock (_lock) return !Alive(_proc); } }

        public void Start(bool loop)
        {
            lock (_lock)
            {
                if (_disposed) return;
                _loop = loop;
                if (Alive(_proc))
                {
                    if (_paused)
                    {
                        SysKill(_proc!.Id, SIGCONT);
                        _paused = false;
                    }
                    return;
                }
                Spawn();
            }
        }

        private void Spawn()
        {
            ProcessStartInfo psi = new ProcessStartInfo(Player!)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true, // ffplay reads keys from stdin otherwise
            };
            foreach (string a in Args(_file)) psi.ArgumentList.Add(a);

            Process p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (_, _) => { };
            p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Log.Write($"{Player}: {e.Data}"); };
            p.Exited += OnExited;
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            lock (_live) _live.Add(p);
            _proc = p;
            _paused = false;
        }

        private void OnExited(object? sender, EventArgs e)
        {
            if (sender is not Process p) return;
            lock (_live) _live.Remove(p);
            lock (_lock)
            {
                // Rewind/Dispose clear _proc before killing, so only a natural end loops
                if (p != _proc || !_loop || _disposed) return;
                try { Spawn(); }
                catch (Exception ex) { Log.Write("audio player restart failed: " + ex.Message); }
            }
        }

        public void Pause()
        {
            lock (_lock)
            {
                if (!Alive(_proc) || _paused) return;
                SysKill(_proc!.Id, SIGSTOP);
                _paused = true;
            }
        }

        public void Rewind()
        {
            lock (_lock) KillCurrent();
        }

        public void Dispose()
        {
            lock (_lock)
            {
                _disposed = true;
                KillCurrent();
            }
        }

        private void KillCurrent()
        {
            Process? p = _proc;
            _proc = null;
            _paused = false;
            if (p == null) return;
            try { p.Kill(); } catch { }
            lock (_live) _live.Remove(p);
        }
    }

    /// <summary>
    /// Windows fallback (the original used NAudio): winmm's MCI, run on the UI thread
    /// </summary>
    internal sealed class MciVoice : IVoice
    {
        [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "mciSendStringW")]
        private static extern int mciSendString(string command, StringBuilder? ret, int retLength, IntPtr callback);

        private static int _counter;
        private readonly string _alias;
        private bool _disposed;

        public MciVoice(string file)
        {
            _alias = "rans0m" + Interlocked.Increment(ref _counter);
            int err = Send($"open \"{file}\" type mpegvideo alias {_alias}");
            if (err != 0) throw new InvalidOperationException($"MCI open failed ({err})");
        }

        private static T OnUi<T>(Func<T> f) =>
            Dispatcher.UIThread.CheckAccess() ? f() : Dispatcher.UIThread.Invoke(f);

        private static int Send(string cmd) => OnUi(() => mciSendString(cmd, null, 0, IntPtr.Zero));

        private string Mode
        {
            get
            {
                if (_disposed) return "closed";
                return OnUi(() =>
                {
                    StringBuilder sb = new StringBuilder(64);
                    mciSendString($"status {_alias} mode", sb, sb.Capacity, IntPtr.Zero);
                    return sb.ToString().Trim().ToLowerInvariant();
                });
            }
        }

        public bool IsPlaying => Mode == "playing";
        public bool IsFinished => Mode is not ("playing" or "paused" or "seeking");

        public void Start(bool loop)
        {
            if (_disposed) return;
            string mode = Mode;
            string repeat = loop ? " repeat" : "";
            if (mode == "playing" && !loop) return;
            // "play" carries on from the current position when paused; a finished sound starts over
            Send(mode is "paused" or "playing" ? $"play {_alias}{repeat}" : $"play {_alias} from 0{repeat}");
        }

        public void Pause() { if (!_disposed) Send($"pause {_alias}"); }

        public void Rewind()
        {
            if (_disposed) return;
            Send($"stop {_alias}");
            Send($"seek {_alias} to start");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Send($"close {_alias}");
        }
    }

    /// <summary>
    /// Same surface as the NAudio-based SoundHandle of the Windows version
    /// </summary>
    public class SoundHandle
    {
        private static readonly List<SoundHandle> _oneShots = new();
        private static Timer? _reaper;

        private readonly string _asset;
        private IVoice? _voice;
        private bool _tried;

        private SoundHandle(string asset)
        {
            _asset = asset;
        }

        /// <summary>
        /// Created on first use so making the overlay never waits on the audio system
        /// </summary>
        private IVoice? Voice
        {
            get
            {
                if (_tried) return _voice;
                _tried = true;
                try { _voice = Audio.CreateVoice(_asset); }
                catch (Exception e) { Log.Write($"couldn't load {_asset}: {e.Message}"); }
                return _voice;
            }
        }

        /// <param name="asset">Path inside Assets/, e.g. "Sounds/spawn.wav"</param>
        public static SoundHandle Create(string asset) => new SoundHandle(asset);

        /// <summary>
        /// Plays a sound once and frees it when it's done
        /// </summary>
        public static void PlayOnce(string asset)
        {
            void Go()
            {
                SoundHandle s = new SoundHandle(asset);
                if (s.Voice == null) return;
                s.Play();
                lock (_oneShots)
                {
                    _oneShots.Add(s);
                    _reaper ??= new Timer(_ => Reap(), null, 1000, 1000);
                }
            }

            // MCI lives on the UI thread anyway; everything else loads off it
            if (Audio.Backend == "mci") Dispatcher.UIThread.Post(() => Safe(Go));
            else Task.Run(() => Safe(Go));
        }

        private static void Reap()
        {
            List<SoundHandle> done = new();
            lock (_oneShots)
            {
                for (int i = _oneShots.Count - 1; i >= 0; i--)
                {
                    bool finished = true;
                    try { finished = _oneShots[i]._voice?.IsFinished ?? true; } catch { }
                    if (finished)
                    {
                        done.Add(_oneShots[i]);
                        _oneShots.RemoveAt(i);
                    }
                }
            }
            foreach (SoundHandle s in done) s.Stop();
        }

        private static void Safe(Action a)
        {
            try { a(); }
            catch (Exception e) { Log.Write("audio error: " + e.Message); }
        }

        /// <summary>
        /// Starts/resumes playback; does nothing if it's already playing (WaveOut behavior)
        /// </summary>
        public void Play() => Safe(() =>
        {
            IVoice? v = Voice;
            if (v == null || v.IsPlaying) return;
            v.Start(false);
        });

        internal bool IsPlaying
        {
            get { try { return _voice?.IsPlaying ?? false; } catch { return false; } }
        }

        public void PlayLooping() => Safe(() => Voice?.Start(true));
        public void Pause() => Safe(() => _voice?.Pause());
        public void Reset() => Safe(() => _voice?.Rewind());

        public void Stop() => Safe(() =>
        {
            IVoice? v = _voice;
            _voice = null;
            v?.Dispose();
        });
    }
}
