using Godot;

public partial class SoundManager : Node
{
    public static SoundManager Instance { get; private set; }

    public const string MasterBus = "Master";
    public const string MusicBus = "Music";
    public const string SfxBus = "SFX";

    [ExportGroup("Music")]
    [Export] public AudioStreamPlayer MusicPlayer;
    [Export] public AudioStream MenuMusic;
    [Export] public AudioStream LevelMusic;

    [ExportGroup("Sound Effects")]
    [Export] public AudioStreamPlayer ButtonPlayer;

    public override void _Ready()
    {
        if (Instance != null && Instance != this)
        {
            QueueFree();
            return;
        }

        Instance = this;

        ProcessMode = ProcessModeEnum.Always;

        SetupAudioBuses();
    }

    // Audio Bus Management

    private void SetupAudioBuses()
    {
        if (MusicPlayer != null)
            MusicPlayer.Bus = MusicBus;

        if (ButtonPlayer != null)
            ButtonPlayer.Bus = SfxBus;
    }

    public void SetVolume(string busName, float volume)
    {
        int busIndex = AudioServer.GetBusIndex(busName);

        if (busIndex == -1)
        {
            GD.PushWarning($"Audio bus '{busName}' not found.");
            return;
        }

        volume = Mathf.Clamp(volume, 0.0f, 1.0f);

        AudioServer.SetBusMute(busIndex, volume <= 0.0f);

        AudioServer.SetBusVolumeDb(
            busIndex,
            Mathf.LinearToDb(Mathf.Max(volume, 0.0001f))
        );
    }

    public float GetVolume(string busName)
    {
        int busIndex = AudioServer.GetBusIndex(busName);

        if (busIndex == -1)
            return 1.0f;

        if (AudioServer.IsBusMute(busIndex))
            return 0.0f;

        return Mathf.DbToLinear(
            AudioServer.GetBusVolumeDb(busIndex)
        );
    }

    public void SetMasterVolume(float volume)
    {
        SetVolume(MasterBus, volume);
    }

    public void SetMusicVolume(float volume)
    {
        SetVolume(MusicBus, volume);
    }

    public void SetSfxVolume(float volume)
    {
        SetVolume(SfxBus, volume);
    }

    // Sound Effects

    public void PlayButtonSound()
    {
        PlaySfx(ButtonPlayer);
    }

    private void PlaySfx(AudioStreamPlayer player)
    {
        if (player == null)
            return;

        player.Play();
    }

    // Music

    public void PlayMenuMusic()
    {
        PlayMusic(MenuMusic);
    }

    public void PlayLevelMusic()
    {
        PlayMusic(LevelMusic);
    }

    public void StopMusic()
    {
        if (MusicPlayer != null)
            MusicPlayer.Stop();
    }

    private void PlayMusic(AudioStream music)
    {
        if (MusicPlayer == null || music == null)
            return;

        if (music is AudioStreamOggVorbis ogg)
            ogg.Loop = true;
        else if (music is AudioStreamMP3 mp3)
            mp3.Loop = true;
        else if (music is AudioStreamWav wav)
            wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;

        if (MusicPlayer.Stream == music && MusicPlayer.Playing)
            return;

        MusicPlayer.Stop();
        MusicPlayer.Stream = music;
        MusicPlayer.Play();
    }
}