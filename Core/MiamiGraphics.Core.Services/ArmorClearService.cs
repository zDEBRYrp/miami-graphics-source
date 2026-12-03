using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services;

public sealed class ArmorClearService
{
	private static readonly JsonSerializerOptions JsonOpts = CreateJsonOptions();

	public ArmorClearResult Clear(ArmorClearRequest request)
	{
		SoundWearShadow.ArmorClearTicket shadow = null;
		if (!SoundWearShadow.Off("wear.armor_clear"))
		{
			ResolvedComponentMap resolvedComponentMap = LoadComponentMap(request.RecipientPatchRoot);
			List<string> armorPaths = ((resolvedComponentMap != null && resolvedComponentMap.Components.TryGetValue("armor", out ComponentInfo value) && value != null && value.IsFound) ? value.InternalPaths : new List<string>());
			shadow = SoundWearShadow.ArmorClearBefore(request.RecipientPatchRoot, armorPaths);
		}
		Stopwatch sw = Stopwatch.StartNew();
		try
		{
			ArmorClearResult armorClearResult = ClearInner(request, out var noArmor);
			Report(armorClearResult, noArmor, null);
			return armorClearResult;
		}
		catch (Exception ex)
		{
			Report(null, noArmor2: false, ex.GetType().Name + ": " + ex.Message);
			throw;
		}
		void Report(ArmorClearResult? r, bool noArmor2, string? error)
		{
			if (shadow != null)
			{
				IReadOnlyList<string> readOnlyList = r?.ClearedFiles ?? Array.Empty<string>();
				Dictionary<string, (long, string)> dictionary = new Dictionary<string, (long, string)>(StringComparer.OrdinalIgnoreCase);
				foreach (string p in readOnlyList)
				{
					PatchAction patchAction = request.RecipientManifest?.Actions.FirstOrDefault((PatchAction x) => NormalizePath(x.TargetPath) == NormalizePath(p));
					if (patchAction != null)
					{
						dictionary[NormalizePath(p).ToLowerInvariant()] = (patchAction.Size, patchAction.Sha256 ?? "");
					}
				}
				SoundWearShadow.ArmorClearAfter(shadow, request.RecipientPatchRoot, noArmor2, readOnlyList, dictionary, error, sw.ElapsedMilliseconds);
			}
		}
	}

	private ArmorClearResult ClearInner(ArmorClearRequest request, out bool noArmor)
	{
		noArmor = false;
		ResolvedComponentMap resolvedComponentMap = LoadComponentMap(request.RecipientPatchRoot);
		if (resolvedComponentMap == null || !resolvedComponentMap.Components.TryGetValue("armor", out ComponentInfo value) || value == null || !value.IsFound || value.InternalPaths.Count == 0)
		{
			noArmor = true;
			return new ArmorClearResult
			{
				Success = true,
				Message = Loc.T("misc.reduxNoArmorComponent")
			};
		}
		string baseDir = Path.Combine(request.RecipientPatchRoot, "patch_files");
		DiffManifest recipientManifest = request.RecipientManifest;
		List<string> list = new List<string>();
		foreach (string p in value.InternalPaths)
		{
			if (!SafePath.TryResolveInside(baseDir, p, out string fullPath, out string error))
			{
				Console.WriteLine($"[ArmorClear] WARN: путь '{p}' отклонён ({error}) - пропуск.");
				continue;
			}
			if (!File.Exists(fullPath))
			{
				Console.WriteLine("[ArmorClear] Пропуск " + p + ": файл отсутствует.");
				continue;
			}
			try
			{
				OverwriteWithEmptyRpf(fullPath);
				Console.WriteLine($"[ArmorClear] {p} → перезаписан пустым RPF7 ({new FileInfo(fullPath).Length} байт)");
			}
			catch (Exception ex)
			{
				Console.WriteLine("[ArmorClear] Не удалось обнулить " + fullPath + ": " + ex.Message);
				continue;
			}
			byte[] array = File.ReadAllBytes(fullPath);
			string sha = ComputeSha256(array);
			PatchAction patchAction = recipientManifest.Actions.FirstOrDefault((PatchAction a) => NormalizePath(a.TargetPath) == NormalizePath(p));
			if (patchAction != null)
			{
				patchAction.Size = array.LongLength;
				patchAction.Sha256 = sha;
			}
			else
			{
				recipientManifest.Actions.Add(new PatchAction
				{
					Type = ActionType.Replace,
					TargetPath = NormalizePath(p),
					SourcePath = "patch_files/" + NormalizePath(p),
					Size = array.LongLength,
					Sha256 = sha,
					IsWholeReplaceNestedRpf = true
				});
			}
			list.Add(p);
		}
		PatchCustomizationSupport.RecalculateTotalPatchSize(recipientManifest);
		return new ArmorClearResult
		{
			Success = true,
			Message = Loc.T("misc.armorRpfCleared", ("count", list.Count)),
			ClearedFiles = list
		};
	}

	private static void OverwriteWithEmptyRpf(string targetPath)
	{
		RageArchiveEncryption7 encryption = RageArchiveEncryption7.None;
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(targetPath);
			encryption = rageArchiveWrapper.archive_.Encryption;
		}
		catch
		{
		}
		string text = targetPath + ".clear.tmp";
		if (File.Exists(text))
		{
			File.Delete(text);
		}
		try
		{
			using (RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Create(text))
			{
				rageArchiveWrapper2.FileName = Path.GetFileName(targetPath);
				rageArchiveWrapper2.archive_.Encryption = encryption;
				rageArchiveWrapper2.Flush();
			}
			File.Delete(targetPath);
			File.Move(text, targetPath);
		}
		catch
		{
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			catch
			{
			}
			throw;
		}
	}

	private static string NormalizePath(string p)
	{
		return (p ?? "").Replace('\\', '/').TrimStart('/').ToLowerInvariant();
	}

	private static string ComputeSha256(byte[] data)
	{
		using SHA256 sHA = SHA256.Create();
		return BitConverter.ToString(sHA.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
	}

	private static ResolvedComponentMap? LoadComponentMap(string reduxRoot)
	{
		string path = Path.Combine(reduxRoot, "component_map.json");
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			return JsonSerializer.Deserialize<ResolvedComponentMap>(File.ReadAllText(path), JsonOpts);
		}
		catch (Exception ex)
		{
			Console.WriteLine("[ArmorClear] Ошибка чтения component_map.json (" + reduxRoot + "): " + ex.Message);
			return null;
		}
	}

	private static JsonSerializerOptions CreateJsonOptions()
	{
		return new JsonSerializerOptions
		{
			PropertyNameCaseInsensitive = true,
			WriteIndented = true,
			Converters = { (JsonConverter)new JsonStringEnumConverter() }
		};
	}
}
