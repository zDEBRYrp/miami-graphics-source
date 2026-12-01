using System;
using System.IO;
using System.Text;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class CoreShadowJournal
{
	private const long MaxBytes = 2097152L;

	private readonly object _gate = new object();

	private readonly string _fileName;

	private string? _pathOverride;

	public static CoreShadowJournal Legit { get; } = new CoreShadowJournal("core-legit-shadow.log");

	public static CoreShadowJournal Hud { get; } = new CoreShadowJournal("core-hud-shadow.log");

	public static CoreShadowJournal Weapons { get; } = new CoreShadowJournal("core-weapons-shadow.log");

	public static CoreShadowJournal Tweaks { get; } = new CoreShadowJournal("core-tweaks-shadow.log");

	public static CoreShadowJournal Tex { get; } = new CoreShadowJournal("core-tex-shadow.log");

	public static CoreShadowJournal World { get; } = new CoreShadowJournal("core-world-shadow.log");

	public static CoreShadowJournal Model { get; } = new CoreShadowJournal("core-model-shadow.log");

	public static CoreShadowJournal Fx { get; } = new CoreShadowJournal("core-fx-shadow.log");

	public static CoreShadowJournal Sound { get; } = new CoreShadowJournal("core-sound-shadow.log");

	public static CoreShadowJournal Wear { get; } = new CoreShadowJournal("core-wear-shadow.log");

	public static CoreShadowJournal Bb { get; } = new CoreShadowJournal("core-bb-shadow.log");

	public static CoreShadowJournal Veg { get; } = new CoreShadowJournal("core-veg-shadow.log");

	public static CoreShadowJournal Opt { get; } = new CoreShadowJournal("core-opt-shadow.log");

	public static CoreShadowJournal Gunsmith { get; } = new CoreShadowJournal("core-gunsmith-shadow.log");

	public static CoreShadowJournal Maps { get; } = new CoreShadowJournal("core-maps-shadow.log");

	public static CoreShadowJournal Primary { get; } = new CoreShadowJournal("core-primary.log");

	public static CoreShadowJournal Fallback { get; } = new CoreShadowJournal("core-fallback.log");

	public string FilePath => _pathOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "logs", _fileName);

	internal bool HasPathOverride => _pathOverride != null;

	private CoreShadowJournal(string fileName)
	{
		_fileName = fileName;
	}

	public static string? MatchOf(string result, string? note)
	{
		if (!(result == "equal"))
		{
			if (result == "diff")
			{
				return "diff";
			}
			return null;
		}
		return (note == "bytes") ? "bytes" : "content";
	}

	internal void UsePathForTests(string? path)
	{
		_pathOverride = path;
	}

	public void Write(string line, string json)
	{
		try
		{
			Console.WriteLine(line);
		}
		catch
		{
		}
		try
		{
			lock (_gate)
			{
				string filePath = FilePath;
				Directory.CreateDirectory(Path.GetDirectoryName(filePath));
				try
				{
					if (File.Exists(filePath) && new FileInfo(filePath).Length > 2097152)
					{
						File.Move(filePath, Path.ChangeExtension(filePath, ".prev.log"), overwrite: true);
					}
				}
				catch
				{
				}
				File.AppendAllText(filePath, json + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			}
		}
		catch
		{
		}
		if (this != Primary && this != Fallback)
		{
			CoreFallback.FromShadowLine(_fileName, json);
		}
	}
}
