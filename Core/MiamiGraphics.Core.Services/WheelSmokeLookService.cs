using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class WheelSmokeLookService
{
	public sealed class Result
	{
		public bool Success { get; init; }

		public string ErrorMessage { get; init; } = "";

		public int Patched { get; init; }
	}

	public Result Apply(string gtaRoot, WheelSmokeLook look, Func<string, byte[]?> liveBytesForPath, Func<string, byte[]?>? stockBytesForPath)
	{
		if (string.IsNullOrWhiteSpace(gtaRoot))
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.gtaNotFoundShort")
			};
		}
		look = WheelSmokeLook.Normalize(look);
		if (stockBytesForPath == null)
		{
			return new Result
			{
				Success = false,
				ErrorMessage = Loc.T("error.wheelSmoke.noCleanCopy")
			};
		}
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "wheelsmoke_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
		string text2 = Path.Combine(text, "patch_files");
		Directory.CreateDirectory(text2);
		DiffManifest diffManifest = new DiffManifest
		{
			ReduxName = "wheel_smoke",
			ParsedAt = DateTime.Now,
			Actions = new List<PatchAction>()
		};
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		Result result;
		try
		{
			Dictionary<string, byte[]> loaded;
			foreach (string item in SmokeInstallService.CoreYptCandidates(gtaRoot, liveBytesForPath, out loaded))
			{
				if (!loaded.TryGetValue(item, out var value) || value == null)
				{
					continue;
				}
				num2++;
				byte[] array = stockBytesForPath(item);
				if (array == null)
				{
					string text3 = SmokeInstallService.VanillaTwin(item);
					if (text3 != null)
					{
						array = stockBytesForPath(text3);
					}
				}
				if (array == null)
				{
					continue;
				}
				string text4 = Path.Combine(text2, RpfDiffEngine.DiskSafePath(item).Replace('/', Path.DirectorySeparatorChar));
				Directory.CreateDirectory(Path.GetDirectoryName(text4));
				File.WriteAllBytes(text4, value);
				string text5 = Path.Combine(text, "stock_" + item.Replace('/', '_'));
				File.WriteAllBytes(text5, array);
				WheelSmokePatcher.Outcome outcome;
				try
				{
					outcome = WheelSmokePatcher.Apply(text4, text5, look);
				}
				catch (Exception ex)
				{
					result = new Result
					{
						Success = false,
						ErrorMessage = Loc.T("error.patchFileFailed", ("path", item), ("reason", ex.Message))
					};
					result = result;
					goto end_IL_00bd;
				}
				if (outcome.Rules != 0)
				{
					num3++;
					if (!File.ReadAllBytes(text4).AsSpan().SequenceEqual(value))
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
			}
			if (num == 0)
			{
				if (num2 != 0)
				{
					result = ((num3 != 0) ? new Result
					{
						Success = true,
						Patched = 0
					} : new Result
					{
						Success = false,
						ErrorMessage = Loc.T("error.wheelSmoke.noRules")
					});
				}
				else
				{
					result = new Result
					{
						Success = false,
						ErrorMessage = Loc.T("error.smokeNoCoreYpt")
					};
				}
			}
			else
			{
				PatchCustomizationSupport.RecalculateTotalPatchSize(diffManifest);
				File.WriteAllText(Path.Combine(text, "manifest.json"), JsonSerializer.Serialize(diffManifest, new JsonSerializerOptions
				{
					WriteIndented = true
				}));
				RpfInjectEngine rpfInjectEngine = new RpfInjectEngine(gtaRoot);
				result = (rpfInjectEngine.InjectPatch(text) ? new Result
				{
					Success = true,
					Patched = num
				} : new Result
				{
					Success = false,
					ErrorMessage = (string.IsNullOrWhiteSpace(rpfInjectEngine.LastError) ? Loc.T("error.injectPatchFalseShort") : rpfInjectEngine.LastError)
				});
			}
			end_IL_00bd:;
		}
		catch (Exception ex2)
		{
			result = new Result
			{
				Success = false,
				ErrorMessage = ex2.Message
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
		return result;
	}
}
