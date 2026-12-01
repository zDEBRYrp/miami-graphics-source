using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MiamiGraphics.Core.Services.Hud;

public static class HudKillMark
{
	public sealed class Saved
	{
		public string Design { get; set; } = "";

		public string Sign { get; set; } = "";
	}

	internal static string? DirOverride;

	private static string PathOf => Path.Combine(DirOverride ?? HudTargetHpInstaller.Root, "kill_mark.json");

	public static Saved? Read()
	{
		try
		{
			if (!File.Exists(PathOf))
			{
				return null;
			}
			Saved saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(PathOf), new JsonSerializerOptions
			{
				PropertyNameCaseInsensitive = true
			});
			return (saved != null && HudKillMarkDesign.Parse(saved.Design) != null) ? saved : null;
		}
		catch
		{
			return null;
		}
	}

	public static void Write(Saved? s)
	{
		string pathOf = PathOf;
		if (s == null)
		{
			try
			{
				if (File.Exists(pathOf))
				{
					File.Delete(pathOf);
				}
				return;
			}
			catch
			{
				return;
			}
		}
		Directory.CreateDirectory(Path.GetDirectoryName(pathOf));
		File.WriteAllText(pathOf + ".tmp", JsonSerializer.Serialize(s), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		File.Move(pathOf + ".tmp", pathOf, overwrite: true);
	}

	public static string ComposeDoc(string? installedDocJson, JsonObject? sign)
	{
		JsonObject jsonObject;
		try
		{
			jsonObject = (JsonNode.Parse(string.IsNullOrWhiteSpace(installedDocJson) ? "{}" : installedDocJson) as JsonObject) ?? new JsonObject();
		}
		catch (JsonException)
		{
			jsonObject = new JsonObject();
		}
		jsonObject.Remove("killSign");
		if (sign != null)
		{
			jsonObject["killSign"] = sign;
		}
		return jsonObject.ToJsonString();
	}
}
