namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundGroupLayout
{
	public string Group { get; }

	public string BaseName { get; }

	public string WaveFolder { get; }

	public string GameRelPath => "x64/audio/" + BaseName + "_game.dat151.rel";

	public string SoundsRelPath => "x64/audio/" + BaseName + "_sounds.dat54.rel";

	public string WaveDir => "x64/audio/sfx/" + WaveFolder;

	public string GameDatTail => "/audio/" + BaseName + "_GAME.DAT";

	public string SoundsDatTail => "/audio/" + BaseName + "_SOUNDS.DAT";

	public string WavePackTail => "/audio/sfx/" + WaveFolder;

	internal GunSoundGroupLayout(string group, string baseName, string waveFolder)
	{
		Group = group;
		BaseName = baseName;
		WaveFolder = waveFolder;
	}

	public string AwcPath(string fileName)
	{
		return WaveDir + "/" + fileName.ToLowerInvariant();
	}

	public string Container(string key)
	{
		return WaveFolder + "/mg_" + key;
	}

	public string NameTableEntry(string key)
	{
		return WaveFolder.ToUpperInvariant() + "\\MG_" + key.ToUpperInvariant();
	}

	public (string File, string Type)[] DataFiles(string device)
	{
		return new (string, string)[3]
		{
			(device + ":/%PLATFORM%" + GameDatTail, "AUDIO_GAMEDATA"),
			(device + ":/%PLATFORM%" + SoundsDatTail, "AUDIO_SOUNDDATA"),
			(device + ":/%PLATFORM%" + WavePackTail, "AUDIO_WAVEPACK")
		};
	}
}
