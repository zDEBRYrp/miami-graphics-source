using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MiamiGraphics.Core.Services.OwnDlc;

public static class PlayServer
{
	public const string Majestic = "majestic";

	public const string RageMp = "ragemp";

	private static readonly object Gate = new object();

	private static string? _cached;

	private static bool _loaded;

	public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config", "play_server.json");

	public static string? Current
	{
		get
		{
			lock (Gate)
			{
				if (!_loaded)
				{
					_cached = Load(DefaultPath);
					_loaded = true;
				}
				return _cached;
			}
		}
	}

	public static bool CurrentIntoUpdateRpf => InstallsIntoUpdateRpf(Current);

	public static string? Parse(string? value)
	{
		switch ((value ?? "").Trim().ToLowerInvariant())
		{
		case "majestic":
			return "majestic";
		case "ragemp":
		case "rage":
		case "rage_mp":
		case "rage-mp":
			return "ragemp";
		default:
			return null;
		}
	}

	public static bool OwnPacksMount(string? server)
	{
		string text = Parse(server);
		if (!(text == "majestic"))
		{
			if (text == "ragemp")
			{
				return false;
			}
			return false;
		}
		return false;
	}

	public static bool InstallsIntoUpdateRpf(string? server)
	{
		return !OwnPacksMount(server);
	}

	public static string? Suggest(bool majesticFound, bool rageMpFound)
	{
		if (!majesticFound)
		{
			if (!rageMpFound)
			{
				return null;
			}
			return "ragemp";
		}
		return "majestic";
	}

	public static string? Load(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return null;
			}
			return Parse(JsonNode.Parse(File.ReadAllText(path))?["server"]?.GetValue<string>());
		}
		catch
		{
			return null;
		}
	}

	public static void Save(string path, string server)
	{
		string text = Parse(server) ?? throw new ArgumentException("unknown play server: " + server, "server");
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		JsonObject jsonObject = new JsonObject
		{
			["server"] = text,
			["chosenAt"] = DateTime.UtcNow.ToString("o")
		};
		string text2 = path + ".tmp";
		File.WriteAllText(text2, jsonObject.ToJsonString(new JsonSerializerOptions
		{
			WriteIndented = true
		}));
		File.Move(text2, path, overwrite: true);
	}

	public static void SetCurrent(string server)
	{
		lock (Gate)
		{
			Save(DefaultPath, server);
			_cached = Parse(server);
			_loaded = true;
		}
	}

	public static string? PlacedFor(bool wrongForMajestic, bool wrongForRageMp, bool inOwnPacks = false)
	{
		if (wrongForMajestic == wrongForRageMp)
		{
			if (!(wrongForMajestic & inOwnPacks))
			{
				return null;
			}
			return "majestic";
		}
		if (!wrongForMajestic)
		{
			return "majestic";
		}
		return "ragemp";
	}

	public static string[] ReinstallFor(bool wrongForMajestic, bool wrongForRageMp)
	{
		if (wrongForMajestic)
		{
			if (wrongForRageMp)
			{
				return new string[2] { "majestic", "ragemp" };
			}
			return new string[1] { "majestic" };
		}
		if (wrongForRageMp)
		{
			return new string[1] { "ragemp" };
		}
		return Array.Empty<string>();
	}
}
