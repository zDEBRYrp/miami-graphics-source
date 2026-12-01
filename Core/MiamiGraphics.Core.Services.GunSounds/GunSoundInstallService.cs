using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundInstallService
{
	public const string StateFileName = "installed.json";

	internal static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		WriteIndented = true,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
		PropertyNameCaseInsensitive = true
	};

	public static string DefaultStatePath()
	{
		return Path.Combine(AppDataRoot.Dir("gunsounds"), "installed.json");
	}

	private static GunSoundHostPaths HostPaths(string gtaRoot, GunSoundInstallOptions? o, GunSoundTargets targets)
	{
		return o?.Host ?? GunSoundHostPaths.ForGame(gtaRoot, targets);
	}

	private static string StatePath(GunSoundInstallOptions? o)
	{
		return o?.StatePath ?? DefaultStatePath();
	}

	public static GunSoundInstallStatus Status(string gtaRoot, GunSoundInstallOptions? o = null)
	{
		GunSoundTargets gunSoundTargets = o?.Targets ?? GunSoundTargets.Load();
		GunSoundInstallStatus gunSoundInstallStatus = new GunSoundInstallStatus
		{
			GtaFound = (!string.IsNullOrWhiteSpace(gtaRoot) && File.Exists(Path.Combine(gtaRoot, "update", "update.rpf"))),
			Installed = ReadState(StatePath(o))
		};
		if (!gunSoundInstallStatus.GtaFound)
		{
			return gunSoundInstallStatus;
		}
		gunSoundInstallStatus.GameBuild = GunSoundTargetsGenerator.ReadGameBuild(gtaRoot);
		gunSoundInstallStatus.SupportedBuild = !string.IsNullOrEmpty(gunSoundInstallStatus.GameBuild) && gunSoundInstallStatus.GameBuild == gunSoundTargets.GameBuild;
		try
		{
			GunSoundHostStatus gunSoundHostStatus = GunSoundHostService.InspectStatus(HostPaths(gtaRoot, o, gunSoundTargets), gunSoundTargets, o?.Sha);
			gunSoundInstallStatus.HostState = gunSoundHostStatus.State;
			gunSoundInstallStatus.HostGuns = gunSoundHostStatus.OurGuns.ToList();
		}
		catch (Exception ex)
		{
			o?.Log?.Invoke("[gunsounds] состояние хоста не прочитано: " + ex.Message);
			gunSoundInstallStatus.HostState = GunSoundHostState.Foreign;
		}
		return gunSoundInstallStatus;
	}

	public static GunSoundInstallResult Apply(string gtaRoot, IReadOnlyDictionary<string, GunSoundGunChoice> choices, GunSoundInstallMeta? meta = null, GunSoundInstallOptions? o = null)
	{
		if (string.IsNullOrWhiteSpace(gtaRoot) || !File.Exists(Path.Combine(gtaRoot, "update", "update.rpf")))
		{
			throw new DirectoryNotFoundException("Папка GTA не найдена.");
		}
		if (choices == null || choices.Count == 0)
		{
			throw new ArgumentException("Не выбран ни один звук.", "choices");
		}
		GunSoundTargets targets = o?.Targets ?? GunSoundTargets.Load();
		GunSoundPayload gunSoundPayload = GunSoundPayloadBuilder.Build(new GunSoundBuildRequest
		{
			GtaRoot = gtaRoot,
			Guns = new Dictionary<string, GunSoundGunChoice>(choices, StringComparer.OrdinalIgnoreCase),
			Targets = targets,
			Index = o?.Index,
			Log = o?.Log
		});
		GunSoundHostResult gunSoundHostResult = GunSoundHostService.Apply(HostPaths(gtaRoot, o, targets), gunSoundPayload, targets, o?.Sha, o?.Log);
		GunSoundInstalledState gunSoundInstalledState = new GunSoundInstalledState
		{
			Selection = meta?.Selection?.DeepClone(),
			PackId = meta?.PackId,
			PackName = meta?.PackName,
			HostSha = gunSoundHostResult.HostSha256,
			BaseKind = ((gunSoundHostResult.Base == GunSoundHostBase.Foreign) ? "foreign" : "vanilla"),
			GameBuild = GunSoundTargetsGenerator.ReadGameBuild(gtaRoot),
			AppliedAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
			Guns = gunSoundPayload.Guns.ToList(),
			Warnings = gunSoundPayload.Warnings.ToList(),
			BankBytes = new Dictionary<string, int>(gunSoundPayload.BankBytes),
			GunGroups = new Dictionary<string, string>(gunSoundPayload.GunGroups),
			NoTailGuns = (from b in gunSoundPayload.Banks.Values
				where b.Tail == GunSoundTail.None
				select b.WeaponKey).OrderBy((string x) => x, StringComparer.Ordinal).ToList()
		};
		WriteState(StatePath(o), gunSoundInstalledState);
		return new GunSoundInstallResult
		{
			State = gunSoundInstalledState,
			Host = gunSoundHostResult,
			Guns = gunSoundInstalledState.Guns,
			Warnings = gunSoundInstalledState.Warnings
		};
	}

	public static GunSoundInstallResult Remove(string gtaRoot, GunSoundInstallOptions? o = null)
	{
		GunSoundTargets targets = o?.Targets ?? GunSoundTargets.Load();
		GunSoundHostResult host = GunSoundHostService.Remove(HostPaths(gtaRoot, o, targets), targets, o?.Sha, o?.Log);
		string path = StatePath(o);
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch (Exception ex)
		{
			o?.Log?.Invoke("[gunsounds] installed.json не удалён: " + ex.Message);
		}
		return new GunSoundInstallResult
		{
			State = null,
			Host = host
		};
	}

	public static GunSoundInstalledState? ReadState(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return null;
			}
			return JsonSerializer.Deserialize<GunSoundInstalledState>(File.ReadAllText(path), Json);
		}
		catch
		{
			return null;
		}
	}

	public static void WriteState(string path, GunSoundInstalledState state)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
		string text = path + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(state, Json));
		File.Move(text, path, overwrite: true);
	}
}
