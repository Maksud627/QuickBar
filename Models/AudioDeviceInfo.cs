namespace QuickBar.Models;

public sealed class AudioDeviceInfo
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public bool IsDefault { get; init; }
    public bool IsCapture { get; init; }
}

public sealed record AudioStateSnapshot(
    bool HasMic,
    string MicName,
    bool IsMicMuted,
    float MicVolume,
    float MicPeakLevel,
    bool HasSpeaker,
    string SpeakerName,
    bool IsSpeakerMuted,
    float SpeakerVolume);
