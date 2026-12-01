using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class SmokeInstallService
{
	public sealed class Result
	{
		public bool Success { get; init; }

		public string ErrorMessage { get; init; } = "";

		public int Patched { get; init; }

		public bool UsedStockBase { get; init; }
	}

	public sealed record CutProbe(bool Found, IReadOnlyList<string> Cut);

	public static readonly string[] CoreYptTargets = new string[3] { "x64/patch/data/effects/ptfx.rpf/core.ypt", "x64/patch/data/effects/ptfx_hi.rpf/core.ypt", "x64/patch/data/effects/ptfx_lo.rpf/core.ypt" };

	private static byte[] PickBase(string internalPath, byte[] live, string scratchDir, Func<string, byte[]?>? stockBytesForPath, ref bool usedStock)
	{
		if (stockBytesForPath == null)
		{
			return live;
		}
		string text = Path.Combine(scratchDir, "probe_" + internalPath.Replace('/', '_'));
		File.WriteAllBytes(text, live);
		try
		{
			if (!CoreYptTexturePatcher.HasStubTexture(text, TracerBuilderService.SmokeTextureNames))
			{
				return live;
			}
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
		byte[] array = stockBytesForPath(internalPath);
		string text2 = ((array == null) ? VanillaTwin(internalPath) : null);
		if (text2 != null)
		{
			array = stockBytesForPath(text2);
		}
		if (array == null)
		{
			Console.WriteLine("[Smoke] " + internalPath + ": дым вырезан заглушкой, а чистой копии нет - правлю живой");
			return live;
		}
		Console.WriteLine((text2 == null) ? ("[Smoke] " + internalPath + ": дым в живом core.ypt вырезан заглушкой - беру core.ypt из чистой копии") : ("[Smoke] " + internalPath + ": дым вырезан заглушкой, в чистой копии такого пути нет - беру ванильный " + text2));
		usedStock = true;
		return array;
	}

	internal static string? VanillaTwin(string internalPath)
	{
		if (CoreYptTargets.Contains(internalPath, StringComparer.OrdinalIgnoreCase))
		{
			return null;
		}
		string text = internalPath.ToLowerInvariant();
		if (!text.Contains("ptfx_hi"))
		{
			if (!text.Contains("ptfx_lo"))
			{
				return CoreYptTargets[0];
			}
			return CoreYptTargets[2];
		}
		return CoreYptTargets[1];
	}

	internal static List<string> CoreYptCandidates(string gtaRoot, Func<string, byte[]?> bytesForPath, out Dictionary<string, byte[]> loaded)
	{
		loaded = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		string[] coreYptTargets = CoreYptTargets;
		foreach (string text in coreYptTargets)
		{
			byte[] array = bytesForPath(text);
			if (array != null)
			{
				loaded[text] = array;
				list.Add(text);
			}
		}
		if (list.Count > 0)
		{
			return list;
		}
		foreach (string item in PatchCustomizationSupport.FindInternalPathsDeepWhere(gtaRoot, (string name) => name.Equals("core.ypt", StringComparison.OrdinalIgnoreCase), 24))
		{
			byte[] array2 = bytesForPath(item);
			if (array2 != null)
			{
				loaded[item] = array2;
				list.Add(item);
			}
		}
		return list;
	}

	public static CutProbe DetectCut(string gtaRoot, Func<string, byte[]?> bytesForPath)
	{
		List<string> list = CoreYptCandidates(gtaRoot, bytesForPath, out Dictionary<string, byte[]> loaded);
		List<string> list2 = new List<string>();
		if (list.Count == 0)
		{
			return new CutProbe(Found: false, list2);
		}
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "smoke_probe_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			foreach (string item in list)
			{
				string text2 = Path.Combine(text, "probe_" + item.Replace('/', '_'));
				File.WriteAllBytes(text2, loaded[item]);
				foreach (string item2 in CoreYptTexturePatcher.CutReasons(text2, TracerBuilderService.SmokeTextureNames))
				{
					list2.Add(item + ": " + item2);
				}
			}
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
		return new CutProbe(Found: true, list2);
	}

	public Result Apply(string gtaRoot, string smokeDdsDir, Func<string, byte[]?> cleanBytesForPath, Func<string, byte[]?>? stockBytesForPath = null)
	{
		if (string.IsNullOrWhiteSpace(gtaRoot))
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.gtaNotFoundShort")
			};
		}
		if (!Directory.Exists(smokeDdsDir))
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.smokeDirNotFound", ("path", smokeDdsDir))
			};
		}
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "smoke_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
		string text2 = Path.Combine(text, "patch_files");
		Directory.CreateDirectory(text2);
		DiffManifest diffManifest = new DiffManifest
		{
			ReduxName = "smoke",
			ParsedAt = DateTime.Now,
			Actions = new List<PatchAction>()
		};
		Dictionary<string, CoreYptTexturePatcher.TextureSource> dictionary = new Dictionary<string, CoreYptTexturePatcher.TextureSource>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, byte[]> dictionary2;
		try
		{
			dictionary2 = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
			string[] smokeTextureNames = TracerBuilderService.SmokeTextureNames;
			foreach (string text3 in smokeTextureNames)
			{
				string path = Path.Combine(smokeDdsDir, text3 + ".dds");
				if (File.Exists(path))
				{
					byte[] dds = File.ReadAllBytes(path);
					dictionary2[text3] = CoreYptTexturePatcher.DdsPixelData(dds);
					dictionary[text3] = CoreYptTexturePatcher.ParseDds(dds);
				}
			}
		}
		catch (Exception ex)
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.smokeReadFailed", ("reason", ex.Message))
			};
		}
		if (dictionary2.Count == 0)
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.smokeNoTexturesInDir", ("path", smokeDdsDir))
			};
		}
		int num = 0;
		bool usedStock = false;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		try
		{
			Dictionary<string, byte[]> loaded;
			foreach (string item in CoreYptCandidates(gtaRoot, cleanBytesForPath, out loaded))
			{
				if (!loaded.TryGetValue(item, out var value) || value == null)
				{
					continue;
				}
				num2++;
				value = PickBase(item, value, text, stockBytesForPath, ref usedStock);
				string text4 = Path.Combine(text2, RpfDiffEngine.DiskSafePath(item).Replace('/', Path.DirectorySeparatorChar));
				Directory.CreateDirectory(Path.GetDirectoryName(text4));
				File.WriteAllBytes(text4, value);
				bool flag;
				try
				{
					flag = CoreYptTexturePatcher.ReplacePixelDataInPlace(text4, dictionary2, out var matchedNames, out var lengthSkipped, dictionary) > 0;
					if (matchedNames > 0)
					{
						num3++;
					}
					if (lengthSkipped > 0)
					{
						num4++;
					}
				}
				catch (Exception ex2)
				{
					return new Result
					{
						Success = false,
						ErrorMessage = Loc.T("error.patchFileFailed", ("path", item), ("reason", ex2.Message))
					};
				}
				if (flag)
				{
					PatchCustomizationSupport.UpsertPatchAction(diffManifest, text, new PatchWorkspaceFile
					{
						TargetPath = item,
						PhysicalPath = text4,
						ActionType = ActionType.Replace
					});
					num++;
				}
			}
			if (num == 0)
			{
				if (num2 == 0)
				{
					return new Result
					{
						Success = false,
						ErrorMessage = Loc.T("error.smokeNoCoreYpt")
					};
				}
				if (num3 == 0)
				{
					return new Result
					{
						Success = false,
						ErrorMessage = Loc.T("error.smokeNoNamesInYpt", ("count", num2))
					};
				}
				if (num4 > 0)
				{
					return new Result
					{
						Success = false,
						ErrorMessage = Loc.T("error.smokeLengthMismatch")
					};
				}
				return new Result
				{
					Success = false,
					ErrorMessage = Loc.T("error.smokeTexturesNotFoundAnywhere")
				};
			}
			PatchCustomizationSupport.RecalculateTotalPatchSize(diffManifest);
			File.WriteAllText(Path.Combine(text, "manifest.json"), JsonSerializer.Serialize(diffManifest, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			RpfInjectEngine rpfInjectEngine = new RpfInjectEngine(gtaRoot);
			if (!rpfInjectEngine.InjectPatch(text))
			{
				return new Result
				{
					Success = false,
					ErrorMessage = (string.IsNullOrWhiteSpace(rpfInjectEngine.LastError) ? Loc.T("error.injectPatchFalseShort") : rpfInjectEngine.LastError)
				};
			}
			return new Result
			{
				Success = true,
				Patched = num,
				UsedStockBase = usedStock
			};
		}
		catch (Exception ex3)
		{
			return new Result
			{
				Success = false,
				ErrorMessage = ex3.Message
			};
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	public Result Restore(string gtaRoot, Func<string, byte[]?> liveBytesForPath, Func<string, byte[]?> stockBytesForPath)
	{
		if (string.IsNullOrWhiteSpace(gtaRoot))
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.gtaNotFoundShort")
			};
		}
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "smoke_restore_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
		string text2 = Path.Combine(text, "patch_files");
		string text3 = Path.Combine(text, "stock");
		Directory.CreateDirectory(text2);
		Directory.CreateDirectory(text3);
		DiffManifest diffManifest = new DiffManifest
		{
			ReduxName = "smoke_restore",
			ParsedAt = DateTime.Now,
			Actions = new List<PatchAction>()
		};
		int num = 0;
		bool usedStock = false;
		try
		{
			Dictionary<string, byte[]> loaded;
			foreach (string item in CoreYptCandidates(gtaRoot, liveBytesForPath, out loaded))
			{
				if (!loaded.TryGetValue(item, out var value) || value == null)
				{
					continue;
				}
				byte[] array = stockBytesForPath(item);
				if (array == null)
				{
					continue;
				}
				if (PickBase(item, value, text, stockBytesForPath, ref usedStock) != value)
				{
					string text4 = Path.Combine(text2, RpfDiffEngine.DiskSafePath(item).Replace('/', Path.DirectorySeparatorChar));
					Directory.CreateDirectory(Path.GetDirectoryName(text4));
					File.WriteAllBytes(text4, array);
					PatchCustomizationSupport.UpsertPatchAction(diffManifest, text, new PatchWorkspaceFile
					{
						TargetPath = item,
						PhysicalPath = text4,
						ActionType = ActionType.Replace
					});
					num++;
					continue;
				}
				string text5 = Path.Combine(text3, item.Replace('/', '_'));
				File.WriteAllBytes(text5, array);
				Dictionary<string, byte[]> dictionary = CoreYptTexturePatcher.ExtractPixelData(text5, TracerBuilderService.SmokeTextureNames);
				if (dictionary.Count != 0)
				{
					Dictionary<string, CoreYptTexturePatcher.TextureSource> adaptSources = CoreYptTexturePatcher.ExtractSources(text5, TracerBuilderService.SmokeTextureNames);
					string text6 = Path.Combine(text2, RpfDiffEngine.DiskSafePath(item).Replace('/', Path.DirectorySeparatorChar));
					Directory.CreateDirectory(Path.GetDirectoryName(text6));
					File.WriteAllBytes(text6, value);
					if (CoreYptTexturePatcher.ReplacePixelDataInPlace(text6, dictionary, out var _, out var _, adaptSources) != 0)
					{
						PatchCustomizationSupport.UpsertPatchAction(diffManifest, text, new PatchWorkspaceFile
						{
							TargetPath = item,
							PhysicalPath = text6,
							ActionType = ActionType.Replace
						});
						num++;
					}
				}
			}
			if (num == 0)
			{
				return new Result
				{
					Success = false,
					ErrorMessage = Loc.T("error.noCoreYptForSmokeRestore")
				};
			}
			PatchCustomizationSupport.RecalculateTotalPatchSize(diffManifest);
			File.WriteAllText(Path.Combine(text, "manifest.json"), JsonSerializer.Serialize(diffManifest, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			RpfInjectEngine rpfInjectEngine = new RpfInjectEngine(gtaRoot);
			if (!rpfInjectEngine.InjectPatch(text))
			{
				return new Result
				{
					Success = false,
					ErrorMessage = (string.IsNullOrWhiteSpace(rpfInjectEngine.LastError) ? Loc.T("error.injectPatchFalseShort") : rpfInjectEngine.LastError)
				};
			}
			return new Result
			{
				Success = true,
				Patched = num,
				UsedStockBase = usedStock
			};
		}
		catch (Exception ex)
		{
			return new Result
			{
				Success = false,
				ErrorMessage = ex.Message
			};
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}
}
