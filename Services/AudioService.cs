using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using QuickBar.Models;

namespace QuickBar.Services;

public sealed class AudioService : IDisposable
{
    private readonly object _sync = new();
    private IMMDeviceEnumerator? _enumerator;
    private NotificationClient? _notificationClient;

    private IMMDevice? _micDevice;
    private IAudioEndpointVolume? _micVolume;
    private IAudioMeterInformation? _micMeter;
    private VolumeCallback? _micCallback;
    private string _micName = "No Microphone";

    private IMMDevice? _speakerDevice;
    private IAudioEndpointVolume? _speakerVolume;
    private VolumeCallback? _speakerCallback;
    private string _speakerName = "No Speaker";

    private Guid _eventContext = Guid.NewGuid();
    private bool _disposed;

    private readonly byte[] _muteBeepWav;
    private readonly byte[] _unmuteBeepWav;

    public bool MuteAllMicrophones { get; set; } = true;
    public bool PlayMuteSound { get; set; } = true;

    public event Action? StateChanged;
    public event Action? DevicesChanged;

    public AudioService()
    {
        _muteBeepWav = GenerateToneWav(520, 380, 95, 0.14);
        _unmuteBeepWav = GenerateToneWav(440, 660, 95, 0.14);

        try
        {
            var type = Type.GetTypeFromCLSID(CoreAudioGuids.CLSID_MMDeviceEnumerator);
            if (type != null)
            {
                _enumerator = (IMMDeviceEnumerator?)Activator.CreateInstance(type);
                if (_enumerator != null)
                {
                    _notificationClient = new NotificationClient(this);
                    _enumerator.RegisterEndpointNotificationCallback(_notificationClient);
                    RefreshDefaultEndpoints();
                }
            }
        }
        catch
        {
            // Keep service resilient if audio subsystem is unavailable.
        }
    }

    public AudioStateSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            bool hasMic = _micVolume != null;
            bool micMuted = false;
            float micVol = 0f;
            float micPeak = 0f;

            if (_micVolume != null)
            {
                try
                {
                    _micVolume.GetMute(out micMuted);
                    _micVolume.GetMasterVolumeLevelScalar(out micVol);
                }
                catch { }
            }

            if (_micMeter != null && !micMuted)
            {
                try
                {
                    _micMeter.GetPeakValue(out micPeak);
                }
                catch { }
            }

            bool hasSpeaker = _speakerVolume != null;
            bool speakerMuted = false;
            float speakerVol = 0f;

            if (_speakerVolume != null)
            {
                try
                {
                    _speakerVolume.GetMute(out speakerMuted);
                    _speakerVolume.GetMasterVolumeLevelScalar(out speakerVol);
                }
                catch { }
            }

            return new AudioStateSnapshot(
                hasMic,
                _micName,
                micMuted,
                micVol,
                micPeak,
                hasSpeaker,
                _speakerName,
                speakerMuted,
                speakerVol);
        }
    }

    public bool ToggleMicMute()
    {
        bool newMuted;
        lock (_sync)
        {
            if (_micVolume == null)
            {
                RefreshDefaultEndpoints();
            }

            if (_micVolume == null)
            {
                return false;
            }

            _micVolume.GetMute(out bool currentlyMuted);
            newMuted = !currentlyMuted;

            if (MuteAllMicrophones && _enumerator != null)
            {
                SetAllCaptureDevicesMute(newMuted);
            }
            else
            {
                _micVolume.SetMute(newMuted, ref _eventContext);
            }
        }

        if (PlayMuteSound)
        {
            PlaySoundAsync(newMuted ? _muteBeepWav : _unmuteBeepWav);
        }

        StateChanged?.Invoke();
        return newMuted;
    }

    public void SetMicMute(bool mute)
    {
        lock (_sync)
        {
            if (_micVolume == null) return;
            if (MuteAllMicrophones && _enumerator != null)
            {
                SetAllCaptureDevicesMute(mute);
            }
            else
            {
                _micVolume.SetMute(mute, ref _eventContext);
            }
        }

        StateChanged?.Invoke();
    }

    public void SetMicVolume(float scalar)
    {
        scalar = Math.Clamp(scalar, 0f, 1f);
        lock (_sync)
        {
            _micVolume?.SetMasterVolumeLevelScalar(scalar, ref _eventContext);
        }
        StateChanged?.Invoke();
    }

    public void AdjustMicVolume(float delta)
    {
        lock (_sync)
        {
            if (_micVolume == null) return;
            _micVolume.GetMasterVolumeLevelScalar(out float current);
            float next = Math.Clamp(current + delta, 0f, 1f);
            _micVolume.SetMasterVolumeLevelScalar(next, ref _eventContext);
        }
        StateChanged?.Invoke();
    }

    public bool ToggleSpeakerMute()
    {
        bool newMuted;
        lock (_sync)
        {
            if (_speakerVolume == null)
            {
                RefreshDefaultEndpoints();
            }

            if (_speakerVolume == null)
            {
                return false;
            }

            _speakerVolume.GetMute(out bool currentlyMuted);
            newMuted = !currentlyMuted;
            _speakerVolume.SetMute(newMuted, ref _eventContext);
        }

        StateChanged?.Invoke();
        return newMuted;
    }

    public void SetSpeakerVolume(float scalar)
    {
        scalar = Math.Clamp(scalar, 0f, 1f);
        lock (_sync)
        {
            if (_speakerVolume == null) return;
            _speakerVolume.SetMasterVolumeLevelScalar(scalar, ref _eventContext);
            if (scalar > 0.005f)
            {
                _speakerVolume.GetMute(out bool muted);
                if (muted)
                {
                    _speakerVolume.SetMute(false, ref _eventContext);
                }
            }
        }
        StateChanged?.Invoke();
    }

    public void AdjustSpeakerVolume(float delta)
    {
        lock (_sync)
        {
            if (_speakerVolume == null) return;
            _speakerVolume.GetMasterVolumeLevelScalar(out float current);
            float next = Math.Clamp(current + delta, 0f, 1f);
            _speakerVolume.SetMasterVolumeLevelScalar(next, ref _eventContext);
            if (delta > 0 && next > 0.005f)
            {
                _speakerVolume.GetMute(out bool muted);
                if (muted)
                {
                    _speakerVolume.SetMute(false, ref _eventContext);
                }
            }
        }
        StateChanged?.Invoke();
    }

    public List<AudioDeviceInfo> GetDevices(bool capture)
    {
        var result = new List<AudioDeviceInfo>();
        lock (_sync)
        {
            if (_enumerator == null) return result;

            var flow = capture ? EDataFlow.eCapture : EDataFlow.eRender;
            string? defaultId = null;

            if (_enumerator.GetDefaultAudioEndpoint(flow, ERole.eConsole, out var defDev) == 0 && defDev != null)
            {
                try
                {
                    defDev.GetId(out defaultId);
                }
                finally
                {
                    Marshal.ReleaseComObject(defDev);
                }
            }

            if (_enumerator.EnumAudioEndpoints(flow, CoreAudioGuids.DEVICE_STATE_ACTIVE, out var collection) != 0 || collection == null)
            {
                return result;
            }

            try
            {
                collection.GetCount(out uint count);
                for (uint i = 0; i < count; i++)
                {
                    if (collection.Item(i, out var dev) != 0 || dev == null) continue;
                    try
                    {
                        dev.GetId(out string id);
                        string name = GetFriendlyName(dev) ?? "Unknown Audio Device";
                        result.Add(new AudioDeviceInfo
                        {
                            Id = id,
                            Name = name,
                            IsDefault = string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase),
                            IsCapture = capture
                        });
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(dev);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(collection);
            }
        }

        return result;
    }

    public bool SetDefaultDevice(string deviceId)
    {
        try
        {
            var policyType = Type.GetTypeFromCLSID(CoreAudioGuids.CLSID_CPolicyConfigClient);
            if (policyType == null) return false;

            var policy = (IPolicyConfig?)Activator.CreateInstance(policyType);
            if (policy == null) return false;

            try
            {
                policy.SetDefaultEndpoint(deviceId, ERole.eConsole);
                policy.SetDefaultEndpoint(deviceId, ERole.eMultimedia);
                policy.SetDefaultEndpoint(deviceId, ERole.eCommunications);
            }
            finally
            {
                Marshal.ReleaseComObject(policy);
            }

            RefreshDefaultEndpoints();
            StateChanged?.Invoke();
            DevicesChanged?.Invoke();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void SetAllCaptureDevicesMute(bool mute)
    {
        if (_enumerator == null) return;

        if (_enumerator.EnumAudioEndpoints(EDataFlow.eCapture, CoreAudioGuids.DEVICE_STATE_ACTIVE, out var collection) != 0 || collection == null)
        {
            _micVolume?.SetMute(mute, ref _eventContext);
            return;
        }

        try
        {
            collection.GetCount(out uint count);
            for (uint i = 0; i < count; i++)
            {
                if (collection.Item(i, out var dev) != 0 || dev == null) continue;
                try
                {
                    var iid = CoreAudioGuids.IID_IAudioEndpointVolume;
                    if (dev.Activate(ref iid, CoreAudioGuids.CLSCTX_ALL, IntPtr.Zero, out var obj) == 0 && obj is IAudioEndpointVolume vol)
                    {
                        try
                        {
                            vol.SetMute(mute, ref _eventContext);
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(vol);
                        }
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(dev);
                }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(collection);
        }
    }

    internal void RefreshDefaultEndpoints()
    {
        lock (_sync)
        {
            if (_disposed || _enumerator == null) return;

            ReleaseMicResources();
            ReleaseSpeakerResources();

            // Default capture (Communications first, fallback to Console)
            IMMDevice? micDev = null;
            if (_enumerator.GetDefaultAudioEndpoint(EDataFlow.eCapture, ERole.eCommunications, out micDev) != 0 || micDev == null)
            {
                _enumerator.GetDefaultAudioEndpoint(EDataFlow.eCapture, ERole.eConsole, out micDev);
            }

            if (micDev != null)
            {
                _micDevice = micDev;
                _micName = GetFriendlyName(micDev) ?? "Microphone";

                var volIid = CoreAudioGuids.IID_IAudioEndpointVolume;
                if (micDev.Activate(ref volIid, CoreAudioGuids.CLSCTX_ALL, IntPtr.Zero, out var volObj) == 0)
                {
                    _micVolume = volObj as IAudioEndpointVolume;
                    if (_micVolume != null)
                    {
                        _micCallback = new VolumeCallback(() => StateChanged?.Invoke());
                        _micVolume.RegisterControlChangeNotify(_micCallback);
                    }
                }

                var meterIid = CoreAudioGuids.IID_IAudioMeterInformation;
                if (micDev.Activate(ref meterIid, CoreAudioGuids.CLSCTX_ALL, IntPtr.Zero, out var meterObj) == 0)
                {
                    _micMeter = meterObj as IAudioMeterInformation;
                }
            }
            else
            {
                _micName = "No Microphone";
            }

            // Default render (Console)
            if (_enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out var spkDev) == 0 && spkDev != null)
            {
                _speakerDevice = spkDev;
                _speakerName = GetFriendlyName(spkDev) ?? "Speakers";

                var volIid = CoreAudioGuids.IID_IAudioEndpointVolume;
                if (spkDev.Activate(ref volIid, CoreAudioGuids.CLSCTX_ALL, IntPtr.Zero, out var volObj) == 0)
                {
                    _speakerVolume = volObj as IAudioEndpointVolume;
                    if (_speakerVolume != null)
                    {
                        _speakerCallback = new VolumeCallback(() => StateChanged?.Invoke());
                        _speakerVolume.RegisterControlChangeNotify(_speakerCallback);
                    }
                }
            }
            else
            {
                _speakerName = "No Output Device";
            }
        }

        StateChanged?.Invoke();
    }

    private static string? GetFriendlyName(IMMDevice device)
    {
        if (device.OpenPropertyStore(CoreAudioGuids.STGM_READ, out var store) != 0 || store == null)
        {
            return null;
        }

        try
        {
            var key = CoreAudioGuids.PKEY_Device_FriendlyName;
            if (store.GetValue(ref key, out var pv) == 0)
            {
                try
                {
                    return pv.GetString();
                }
                finally
                {
                    CoreAudioGuids.PropVariantClear(ref pv);
                }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }

        return null;
    }

    private void ReleaseMicResources()
    {
        if (_micVolume != null && _micCallback != null)
        {
            try { _micVolume.UnregisterControlChangeNotify(_micCallback); } catch { }
        }
        _micCallback = null;

        if (_micMeter != null) { try { Marshal.ReleaseComObject(_micMeter); } catch { } _micMeter = null; }
        if (_micVolume != null) { try { Marshal.ReleaseComObject(_micVolume); } catch { } _micVolume = null; }
        if (_micDevice != null) { try { Marshal.ReleaseComObject(_micDevice); } catch { } _micDevice = null; }
    }

    private void ReleaseSpeakerResources()
    {
        if (_speakerVolume != null && _speakerCallback != null)
        {
            try { _speakerVolume.UnregisterControlChangeNotify(_speakerCallback); } catch { }
        }
        _speakerCallback = null;

        if (_speakerVolume != null) { try { Marshal.ReleaseComObject(_speakerVolume); } catch { } _speakerVolume = null; }
        if (_speakerDevice != null) { try { Marshal.ReleaseComObject(_speakerDevice); } catch { } _speakerDevice = null; }
    }

    private static void PlaySoundAsync(byte[] wavBytes)
    {
        Task.Run(() =>
        {
            try
            {
                using var ms = new MemoryStream(wavBytes);
                using var player = new SoundPlayer(ms);
                player.PlaySync();
            }
            catch { }
        });
    }

    private static byte[] GenerateToneWav(double startHz, double endHz, int durationMs, double amplitude)
    {
        const int sampleRate = 22050;
        int numSamples = sampleRate * durationMs / 1000;
        int dataSize = numSamples * 2;

        using var ms = new MemoryStream(44 + dataSize);
        using var bw = new BinaryWriter(ms);

        // RIFF header
        bw.Write("RIFF".ToCharArray());
        bw.Write(36 + dataSize);
        bw.Write("WAVE".ToCharArray());
        bw.Write("fmt ".ToCharArray());
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)1); // Mono
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data".ToCharArray());
        bw.Write(dataSize);

        double phase = 0.0;
        for (int i = 0; i < numSamples; i++)
        {
            double t = (double)i / numSamples;
            double freq = startHz + (endHz - startHz) * t;
            // Smooth Hann envelope so there are zero clicks
            double env = Math.Sin(Math.PI * t);
            phase += 2.0 * Math.PI * freq / sampleRate;
            short sample = (short)(Math.Sin(phase) * env * amplitude * short.MaxValue);
            bw.Write(sample);
        }

        return ms.ToArray();
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;

            ReleaseMicResources();
            ReleaseSpeakerResources();

            if (_enumerator != null && _notificationClient != null)
            {
                try { _enumerator.UnregisterEndpointNotificationCallback(_notificationClient); } catch { }
            }
            _notificationClient = null;

            if (_enumerator != null)
            {
                try { Marshal.ReleaseComObject(_enumerator); } catch { }
                _enumerator = null;
            }
        }
    }

    private sealed class VolumeCallback(Action onNotify) : IAudioEndpointVolumeCallback
    {
        public int OnNotify(IntPtr pNotify)
        {
            onNotify();
            return 0;
        }
    }

    private sealed class NotificationClient(AudioService owner) : IMMNotificationClient
    {
        public void OnDeviceStateChanged(string deviceId, uint newState) => ScheduleRefresh();
        public void OnDeviceAdded(string pwstrDeviceId) => ScheduleRefresh();
        public void OnDeviceRemoved(string deviceId) => ScheduleRefresh();
        public void OnDefaultDeviceChanged(EDataFlow flow, ERole role, string? defaultDeviceId) => ScheduleRefresh();
        public void OnPropertyValueChanged(string pwstrDeviceId, PROPERTYKEY key) { }

        private void ScheduleRefresh()
        {
            Task.Run(() =>
            {
                owner.RefreshDefaultEndpoints();
                owner.DevicesChanged?.Invoke();
            });
        }
    }
}
