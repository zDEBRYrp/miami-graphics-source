using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.Services.TracerPreview;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxInstaller
{
	private sealed class FxToolBox
	{
		private readonly FxContext _ctx;

		private (string Java, string Jar)? _tools;

		public FxToolBox(FxContext ctx)
		{
			_ctx = ctx;
		}

		public async Task<byte[]> BuildAsync(string key, string noTools, Func<string, string, byte[]> build, Func<byte[]?>? core = null)
		{
			_ctx.Cancel.ThrowIfCancellationRequested();
			byte[] built = FxKillSignFiles.LoadBuilt(key);
			if (built != null)
			{
				return built;
			}
			bool flag = core != null;
			byte[] array = default;
			if (flag)
			{
				array = await Task.Run(core, _ctx.Cancel);
				flag = array != null;
			}
			if (flag)
			{
				return array;
			}
			if (_ctx.KillSignTools == null)
			{
				throw new FxException(noTools);
			}
			_tools.GetValueOrDefault();
			if (!_tools.HasValue)
			{
				_tools = await TrustedToolsAsync(noTools);
			}
			try
			{
				(string Java, string Jar) t = _tools.Value;
				built = await Task.Run(() => build(t.Java, t.Jar), _ctx.Cancel);
			}
			catch (FxException ex) when (((Func<bool>)delegate
			{
				// Could not convert BlockContainer to single expression
				string code = ex.Code;
				return ((code == "killSignTool" || code == "ammoTool") ? true : false) && !Path.IsPathFullyQualified(_tools.Value.Java);
			}).Invoke())
			{
				(string, string) tuple = (await _ctx.KillSignTools(arg: true)) ?? throw new FxException(ex.Code, ("step", "java"));
				if (!IsTrusted(tuple, out string why))
				{
					LogRefused(tuple, why);
					throw new FxException(ex.Code, ("step", "java"));
				}
				_tools = tuple;
				(string Java, string Jar) t2 = tuple;
				built = await Task.Run(() => build(t2.Java, t2.Jar), _ctx.Cancel);
			}
			FxKillSignFiles.SaveBuilt(key, built);
			return built;
		}

		private async Task<(string Java, string Jar)> TrustedToolsAsync(string noTools)
		{
			(string, string) tuple = (await _ctx.KillSignTools(arg: false)) ?? throw new FxException(noTools);
			if (IsTrusted(tuple, out string why))
			{
				return tuple;
			}
			LogRefused(tuple, why);
			if (!ElevatedFolders.IsTrustedToolPath(tuple.Item2, out string _))
			{
				throw new FxException(noTools);
			}
			(string, string) tuple2 = (await _ctx.KillSignTools(arg: true)) ?? throw new FxException(noTools);
			if (IsTrusted(tuple2, out why))
			{
				return tuple2;
			}
			LogRefused(tuple2, why);
			throw new FxException(noTools);
		}

		private static bool IsTrusted((string Java, string Jar) t, out string why)
		{
			if (!ElevatedFolders.IsTrustedToolPath(t.Java, out string reason))
			{
				why = "java: " + reason;
				return false;
			}
			if (!ElevatedFolders.IsTrustedToolPath(t.Jar, out string reason2))
			{
				why = "ffdec.jar: " + reason2;
				return false;
			}
			why = "";
			return true;
		}

		private static void LogRefused((string Java, string Jar) t, string why)
		{
			string text = $"инструменты сборки не запускаю: java=«{t.Java}», ffdec=«{t.Jar}» ({why})";
			Console.WriteLine("[FxInstall] " + text);
			FeatureLog.Write("знак на килле", text);
		}
	}

	private static readonly TimeSpan BloodCacheTtl = TimeSpan.FromHours(24.0);

	public static async Task<FxApplyOutcome> ApplyAsync(FxDoc doc, FxContext ctx, bool heal = false)
	{
		doc = FxDoc.Parse(FxDoc.ToJson(doc), ctx.Lab);
		string workDir = Path.Combine(Path.GetTempPath(), "mg_fxws_" + Guid.NewGuid().ToString("N"));
		RpfUndoLog undo = null;
		FxVerifyResult verify = null;
		List<string> tempFiles = new List<string>();
		try
		{
			if (string.IsNullOrWhiteSpace(ctx.GtaRoot))
			{
				throw new FxException("gtaNotFound");
			}
			P("reading", 5);
			FxLiveBase live = await Task.Run(() => FxLiveBase.Read(ctx.GtaRoot, ctx.Flags, fresh: true));
			if (live.Edition == "enhanced" || live.Cores.Any((FxLiveCore c) => c.Version != 68))
			{
				throw new FxException("needLegacy");
			}
			if (live.Cores.Count == 0)
			{
				throw new FxException((FxVanillaTable.CleanUpdateRpf() == null) ? "noCores" : "noCoresBackup");
			}
			if (live.Metas.Weapons.Count == 0 && doc.Tracers != null)
			{
				throw new FxException("noMetas");
			}
			FxInstalled installed = FxState.ReadInstalled();
			if (installed?.GameBuild != null && live.GameBuild != null && installed.GameBuild != live.GameBuild)
			{
				FxState.ClearCoreCache();
				FxVanillaTable.Invalidate();
			}
			FxPrepared p = await Task.Run(() => FxPlanner.Prepare(doc, live, installed, ctx, heal));
			string updateRpf = live.UpdateRpf;
			LiveFxWorkspace.Staged st = await Task.Run(() => LiveFxWorkspace.Stage(updateRpf, workDir));
			DropQualityArchiveOverlays(st, workDir);
			if (st.Cores == 0)
			{
				throw new FxException((FxVanillaTable.CleanUpdateRpf() == null) ? "noCores" : "noCoresBackup");
			}
			if (live.BloodFx != null)
			{
				st.Original["common/data/effects/bloodfx.dat"] = live.BloodFx;
			}
			if (p.CoresChange)
			{
				foreach (string item3 in st.Original.Keys.ToList())
				{
					string text = FxLiveBase.Norm(item3);
					if (p.Intact.Contains(text) && !(text == FxLiveBase.Norm("common/data/effects/bloodfx.dat")))
					{
						byte[] array = p.BaseBytes(text) ?? PatchCustomizationSupport.GetVanillaBytesForExactPath(ctx.GtaRoot, text);
						if (array != null && File.Exists(Phys(item3)))
						{
							File.WriteAllBytes(Phys(item3), array);
						}
					}
				}
				string text2 = FxLiveBase.Norm("common/data/effects/bloodfx.dat");
				if (p.Intact.Contains(text2) && doc.Blood == null)
				{
					byte[] array2 = p.BaseBytes(text2) ?? PatchCustomizationSupport.GetVanillaBytesForExactPath(ctx.GtaRoot, "common/data/effects/bloodfx.dat");
					if (array2 != null)
					{
						Stage(st, workDir, "common/data/effects/bloodfx.dat", array2);
					}
				}
			}
			if (p.BloodMode != null)
			{
				P("blood", 12);
				if (ctx.Blood == null)
				{
					throw new FxException("blood", ("message", "нет шага крови"));
				}
				string originalCorePath = null;
				string originalBloodFxPath = null;
				if (p.BloodMode == "restore" && installed != null)
				{
					KeyValuePair<string, FxFileRecord> keyValuePair = installed.Files.FirstOrDefault((KeyValuePair<string, FxFileRecord> kv) => FxLiveBase.Norm(kv.Key) == FxLiveBase.Norm(LiveFxWorkspace.CorePaths[0]));
					byte[] array3 = ((keyValuePair.Value != null) ? FxJournal.Load(keyValuePair.Value.Before) : null);
					if (array3 != null)
					{
						tempFiles.Add(originalCorePath = Temp(array3, ".ypt"));
					}
					if (installed.Files.TryGetValue("common/data/effects/bloodfx.dat", out FxFileRecord value))
					{
						byte[] array4 = FxJournal.Load(value.Before);
						if (array4 != null)
						{
							tempFiles.Add(originalBloodFxPath = Temp(array4, ".dat"));
						}
					}
				}
				string bloodKey = ((p.BloodMode == "donor") ? BloodCacheKey(st, workDir, doc.Blood?.Donor) : null);
				if (bloodKey == null || !TryLoadBloodCache(bloodKey, st, workDir))
				{
					Dictionary<string, string> beforeBlood = ((bloodKey == null) ? null : StagedShas(st, workDir));
					if (!(await ctx.Blood(new FxBloodStep
					{
						WorkDir = workDir,
						Manifest = st.Manifest,
						GtaRoot = ctx.GtaRoot,
						Mode = p.BloodMode,
						Donor = doc.Blood?.Donor,
						OriginalCorePath = originalCorePath,
						OriginalBloodFxPath = originalBloodFxPath
					})))
					{
						throw new FxException("blood", ("message", p.BloodMode));
					}
					if (bloodKey != null)
					{
						SaveBloodCache(bloodKey, st, workDir, beforeBlood);
					}
				}
				FxHitTune tune = doc.Blood?.Tune;
				if (tune != null || p.LiveEffects().Any(FxHitTuneBuilder.IsHitEntry))
				{
					P("blood", 14);
					await Task.Run(() =>
					{
						ApplyHitTune(st, workDir, ctx, tune, p);
					});
				}
			}
			if (p.CoresChange && (p.FireOrders.Count > 0 || p.LiveEffects().Any(FxFireBuilder.IsFireEntry)))
			{
				P("fire", 14);
				await LoadFireDonorsAsync(ctx, p);
				await Task.Run(() =>
				{
					ApplyFire(st, workDir, ctx, p);
				});
			}
			if (p.CoresChange && (p.LampFx != null || p.LiveEffects().Any(FxLampFxBuilder.IsLampEntry)))
			{
				P("lampFx", 14);
				await Task.Run(() =>
				{
					ApplyLampFx(st, workDir, ctx, p);
				});
			}
			if (p.MuzzleRefuse != null)
			{
				throw new FxException("muzzleBlocked", ("message", p.MuzzleRefuse));
			}
			if (p.CoresChange && (p.MuzzleOrders.Count > 0 || p.LiveEffects().Any(FxMuzzleBuilder.IsMuzzleEntry)))
			{
				P("muzzle", 14);
				await Task.Run(() =>
				{
					ApplyMuzzle(st, workDir, ctx, p);
				});
			}
			Dictionary<string, FxSlotReport> reports = new Dictionary<string, FxSlotReport>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, byte[]?> donors;
			int done;
			int total;
			if (p.CoresChange)
			{
				P("cores", 15);
				donors = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
				done = 0;
				total = Math.Max(1, st.Cores);
				await Task.Run(() => TracerBuilderService.GraftBaseCores(st.Manifest, workDir, ctx.GtaRoot, useCleanBaseline: false, null, Graft, null, null, "fx-workshop"));
				st.Manifest.Actions.RemoveAll((PatchAction a) => a.Type == ActionType.Delete);
				string path = Phys("common/data/effects/ptxclipregions.dat");
				if (File.Exists(path))
				{
					string text3 = FxVanillaTable.CleanUpdateRpf();
					byte[] array5 = ((text3 != null) ? PatchCustomizationSupport.GetBytesFromArchiveExactPath(text3, "common/data/effects/ptxclipregions.dat") : null);
					string s = FxClipRegions.Build(FxClipRegions.Decode(File.ReadAllBytes(path)), (array5 == null) ? null : FxClipRegions.Decode(array5), FxControls.SlotSourceTextures(p.Slots.Select((FxSlot fxSlot) => fxSlot.Look.Base)));
					File.WriteAllBytes(path, FxClipRegions.Encode(s));
				}
				if (File.Exists(path))
				{
					string text4 = FxVanillaTable.CleanUpdateRpf();
					byte[] array6 = ((text4 != null) ? PatchCustomizationSupport.GetBytesFromArchiveExactPath(text4, "common/data/effects/ptxclipregions.dat") : null);
					string baseText = FxFireClip.Build(FxClipRegions.Decode(File.ReadAllBytes(path)), (array6 == null) ? null : FxClipRegions.Decode(array6), p.FireTextures);
					if (p.HitTuneRan)
					{
						baseText = FxClipRegions.BuildCopies(baseText, (array6 == null) ? null : FxClipRegions.Decode(array6), FxHitTuneBuilder.IsHitEntry, p.HitTextures);
					}
					baseText = FxMuzzleClip.Build(baseText, (array6 == null) ? null : FxClipRegions.Decode(array6), p.MuzzleTextures);
					File.WriteAllBytes(path, FxClipRegions.Encode(baseText));
				}
			}
			P("weapons", 45);
			P("killHits", 50);
			FxToolBox tools = new FxToolBox(ctx);
			List<KeyValuePair<string, byte[]>> signFiles = await BuildKillSignAsync(doc, p, tools, () =>
			{
				P("killSign", 52);
			});
			List<KeyValuePair<string, byte[]>> list = signFiles;
			list.AddRange(await BuildAmmoHudAsync(doc, p, tools, () =>
			{
				P("killSign", 55);
			}));
			List<KeyValuePair<string, byte[]>> files = LiveFxWorkspace.Collect(st);
			string value2;
			string key;
			foreach (KeyValuePair<string, string> metaText in p.MetaTexts)
			{
				metaText.Deconstruct(out value2, out key);
				string path2 = value2;
				string s2 = key;
				AddText(path2, FxWeaponMetas.Encode(s2));
			}
			foreach (KeyValuePair<string, string> modsText in p.ModsTexts)
			{
				modsText.Deconstruct(out key, out value2);
				string path3 = key;
				string s3 = value2;
				AddText(path3, FxWeaponMetas.Encode(s3));
			}
			if (p.VsText != null)
			{
				AddText("common/data/visualsettings.dat", FxVisualSettings.Encode(p.VsText));
			}
			if (p.HitsTexBytes != null)
			{
				AddText("x64/textures/graphics.ytd", p.HitsTexBytes);
			}
			foreach (KeyValuePair<string, byte[]> item4 in signFiles)
			{
				item4.Deconstruct(out value2, out var value3);
				string path4 = value2;
				byte[] bytes = value3;
				AddText(path4, bytes);
			}
			foreach (KeyValuePair<string, byte[]> item5 in files)
			{
				string n = FxLiveBase.Norm(item5.Key);
				if (TracerCoreResolver.QualityArchives.Any((string q) => q == n) && !st.Restored.Contains(n))
				{
					throw new FxException("deleteRefused");
				}
			}
			Dictionary<string, FxFileRecord> records = new Dictionary<string, FxFileRecord>(StringComparer.OrdinalIgnoreCase);
			if (installed != null)
			{
				foreach (KeyValuePair<string, FxFileRecord> file in installed.Files)
				{
					file.Deconstruct(out value2, out var value4);
					string p2 = value2;
					FxFileRecord value5 = value4;
					if (p.Intact.Contains(FxLiveBase.Norm(p2)))
					{
						records[FxLiveBase.Norm(p2)] = value5;
					}
				}
			}
			if (files.Count == 0)
			{
				SaveInstalled(doc, p, live, records);
				FxLiveBase.Invalidate();
				P("done", 100);
				return new FxApplyOutcome
				{
					Success = true,
					Nothing = true,
					Message = Loc.T("progress.fxWorkshop.already")
				};
			}
			P("rollback", 60);
			List<(string, byte[])> list2 = new List<(string, byte[])>();
			foreach (KeyValuePair<string, byte[]> item6 in files)
			{
				string text5 = FxLiveBase.Norm(item6.Key);
				if (p.HealedBase.TryGetValue(text5, out string value6))
				{
					list2.Add((text5, FxWeaponMetas.Encode(value6)));
				}
				else if (!records.ContainsKey(text5))
				{
					byte[] array7 = p.LiveBytes(text5) ?? ((FxLiveBase.Norm(item6.Key) == FxLiveBase.Norm("common/data/effects/bloodfx.dat")) ? live.BloodFx : null);
					if (array7 != null)
					{
						list2.Add((text5, array7));
					}
				}
			}
			CheckDisk(updateRpf, FxJournal.PendingBytes(list2.Select(((string Path, byte[] Bytes) o) => o.Bytes)), ((IEnumerable<KeyValuePair<string, byte[]>>)files).Sum((Func<KeyValuePair<string, byte[]>, long>)((KeyValuePair<string, byte[]> f) => f.Value.Length)));
			Dictionary<string, string> before = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var item7 in list2)
			{
				string item = item7.Item1;
				byte[] item2 = item7.Item2;
				before[item] = FxJournal.Save(item2);
			}
			bool viaCore = false;
			P("writing", 75);
			FxInstallCore coreWrite;
			try
			{
				coreWrite = await Task.Run(() => FxInstallCore.TryWrite(updateRpf, files, ctx.Cancel));
			}
			catch (FxInstallCore.FxInstallUndoFailed)
			{
				throw new FxException("rollbackFailed");
			}
			if (coreWrite != null)
			{
				using (coreWrite)
				{
					P("verifying", 92);
					FxVerifyResult fxVerifyResult = await Task.Run(() => FxVerify.Run(updateRpf, files, p, live.Cores.Select((FxLiveCore c) => c.Path).ToList(), reports));
					if (fxVerifyResult.Passed)
					{
						coreWrite.Commit();
						verify = fxVerifyResult;
						viaCore = true;
						Console.WriteLine($"[FxInstall] записано ядром: файлов {files.Count}");
					}
					else if (!coreWrite.Rollback("fx.install_verify", fxVerifyResult.FirstFailed?.Name))
					{
						throw new FxException("rollbackFailed");
					}
				}
			}
			if (!viaCore)
			{
				try
				{
					undo = await Task.Run(() => RpfUndoLog.Begin(updateRpf));
				}
				catch (Exception ex)
				{
					Console.WriteLine("[FxInstall] журнал отката не начат: " + ex.Message);
					throw new FxException("rollbackMissing");
				}
				P("writing", 75);
				string bloodKey = null;
				bool flag;
				try
				{
					flag = await Task.Run(() => PatchCustomizationSupport.ReplaceFilesInLiveArchive(updateRpf, files, out int _, out List<string> skippedPaths, addMissingPlainPaths: true) && skippedPaths.Count == 0);
				}
				catch (Exception ex2)
				{
					flag = false;
					bloodKey = ex2.Message;
				}
				if (!flag)
				{
					Undo(undo);
					throw new FxException("writeFailed", ("message", bloodKey ?? "ArchiveFix"));
				}
				P("verifying", 92);
				List<string> corePaths = live.Cores.Select((FxLiveCore c) => c.Path).ToList();
				verify = await Task.Run(() => FxVerify.Run(updateRpf, files, p, corePaths, reports));
				if (!verify.Passed)
				{
					Undo(undo);
					FxVerifyCheck firstFailed = verify.FirstFailed;
					throw new FxException("verifyFailed", ("what", Loc.T("progress.fxWorkshop.check." + firstFailed.Name) + ((firstFailed.Detail != null) ? (": " + firstFailed.Detail) : "")));
				}
				await Task.Run((Action)undo.Commit);
			}
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (KeyValuePair<string, byte[]> item8 in files)
			{
				string text6 = FxLiveBase.Norm(item8.Key);
				string written = (dictionary[text6] = (verify.BackShas.TryGetValue(item8.Key, out string value7) ? value7 : FxJournal.Sha(item8.Value)));
				FxFileRecord fxFileRecord = (records.TryGetValue(text6, out FxFileRecord value8) ? value8 : new FxFileRecord
				{
					Before = (before.TryGetValue(text6, out string value9) ? value9 : "")
				});
				if (before.TryGetValue(text6, out string value10) && p.HealedBase.ContainsKey(text6))
				{
					fxFileRecord.Before = value10;
				}
				fxFileRecord.Written = written;
				fxFileRecord.Part = PartOf(text6, p);
				FxFileRecord fxFileRecord2 = fxFileRecord;
				string? key2;
				if (p.SignKeys.TryGetValue(text6, out string value11))
				{
					key2 = value11;
				}
				else
				{
					key2 = (p.HudKeys.TryGetValue(text6, out string value12) ? value12 : null);
				}
				fxFileRecord2.Key = key2;
				if (p.SignRestore.ContainsKey(text6) || p.HudRestore.ContainsKey(text6) || p.StripOnly.Contains(text6))
				{
					records.Remove(text6);
				}
				else if (p.HitsTexRestore && text6 == FxLiveBase.Norm("x64/textures/graphics.ytd"))
				{
					records.Remove(text6);
				}
				else
				{
					records[text6] = fxFileRecord;
				}
			}
			SaveInstalled(doc, p, live, records);
			if (ctx.OnWritten != null)
			{
				try
				{
					await ctx.OnWritten(dictionary);
				}
				catch (Exception ex3)
				{
					Console.WriteLine("[FxInstall] снимок «Окружения» не обновлён: " + ex3.Message);
				}
			}
			FxLiveBase.Invalidate();
			int num = Enumerable.Count(files, (KeyValuePair<string, byte[]> f) => FxPlanner.IsCorePath(f.Key));
			int num2 = p.MuzzleJournal.Select((FxMuzzleJournalEntry j) => j.Weapon).Distinct(StringComparer.Ordinal).Count();
			int num3 = p.Plan.Guns.Select((FxPlanGun g) => g.Id).Concat(p.MuzzleJournal.Select((FxMuzzleJournalEntry j) => j.Weapon)).Distinct(StringComparer.Ordinal)
				.Count();
			Console.WriteLine($"[FxInstall] записано файлов {files.Count}: ядер {num}, мет {p.MetaTexts.Count}, стволов {p.WeaponsChanged}" + ((num2 > 0) ? $", выстрел на {num2}" : "") + ((p.ModsTexts.Count > 0) ? $", таблиц килла {p.ModsTexts.Count}" : "") + ((p.VsText != null) ? ", visualsettings" : "") + ((p.HitsTexBytes != null) ? ", graphics.ytd" : ""));
			P("done", 100);
			return new FxApplyOutcome
			{
				Success = true,
				Message = Loc.T(doc.IsEmpty ? "progress.fxWorkshop.removed" : (heal ? "progress.fxWorkshop.healed" : "progress.fxWorkshop.done")),
				Body = Loc.T("progress.fxWorkshop.doneBody", ("cores", num), ("weapons", num3)) + (p.KillSkipped ? (" " + Loc.T("fxWorkshop.plan.killFlashRemoved")) : ""),
				Verify = verify,
				Cores = num,
				Metas = p.MetaTexts.Count,
				Weapons = num3
			};
			void AddText(string text8, byte[] value13)
			{
				files.RemoveAll((KeyValuePair<string, byte[]> f) => FxLiveBase.Norm(f.Key) == FxLiveBase.Norm(text8));
				files.Add(new KeyValuePair<string, byte[]>(text8, value13));
			}
			byte[]? Donor(string tp)
			{
				string text8 = ((tp.StartsWith("x64/patch/data/effects/ptfx", StringComparison.OrdinalIgnoreCase) && tp.EndsWith(".rpf/core.ypt", StringComparison.OrdinalIgnoreCase)) ? FxLiveBase.Norm(tp) : LiveFxWorkspace.CorePaths[0]);
				if (!donors.TryGetValue(text8, out byte[] value13))
				{
					string text9 = FxVanillaTable.CleanUpdateRpf();
					value13 = ((text9 != null) ? PatchCustomizationSupport.GetBytesFromArchiveExactPath(text9, text8) : null);
					donors[text8] = value13;
				}
				return value13;
			}
			byte[] Graft(byte[] core, string tp)
			{
				ctx.Cancel.ThrowIfCancellationRequested();
				FxSlotReport report;
				byte[] array8;
				if (p.Slots.Count == 0 && !FxYptXml.EffectNames(core).Any(FxSlotBuilder.IsSlotEntry) && !FxYptXml.HasForeignRefsTo(core, FxSlotBuilder.IsSlotEntry))
				{
					report = new FxSlotReport
					{
						Unchanged = true
					};
					array8 = core;
				}
				else
				{
					FxSlotOptions opt = new FxSlotOptions
					{
						Lab = p.SlotOptions.Lab,
						OwnHiddenAllowed = p.SlotOptions.OwnHiddenAllowed,
						CacheDir = p.SlotOptions.CacheDir,
						Where = tp
					};
					byte[] array9 = Donor(tp);
					Stopwatch stopwatch = Stopwatch.StartNew();
					if (FxStructShadow.TrySlotPrimary(tp, core, array9, p.Slots, out byte[] res, out FxSlotReport rep))
					{
						array8 = res;
						report = rep;
					}
					else
					{
						try
						{
							array8 = FxSlotBuilder.Build(core, array9, p.Slots, opt, out report);
						}
						catch (Exception ex7) when (!(ex7 is OperationCanceledException))
						{
							FxStructShadow.Slot(tp, core, array9, p.Slots, null, null, ex7.Message, stopwatch.ElapsedMilliseconds);
							throw;
						}
						FxStructShadow.Slot(tp, core, array9, p.Slots, array8, report, null, stopwatch.ElapsedMilliseconds);
					}
				}
				lock (reports)
				{
					reports[tp] = report;
				}
				P("cores", 15 + 25 * Interlocked.Increment(ref done) / total);
				return array8;
			}
		}
		catch (FxException ex4)
		{
			return new FxApplyOutcome
			{
				Success = false,
				ErrorMessage = ex4.Message,
				Verify = verify
			};
		}
		catch (OperationCanceledException)
		{
			return new FxApplyOutcome
			{
				Success = false,
				ErrorMessage = Loc.T("error.fxWorkshop.cancelled"),
				Verify = verify
			};
		}
		catch (Exception ex6)
		{
			Console.WriteLine($"[FxInstall] FAIL: {ex6}");
			return new FxApplyOutcome
			{
				Success = false,
				ErrorMessage = Loc.T("error.fxWorkshop.failed", ("message", ex6.Message)),
				Verify = verify
			};
		}
		finally
		{
			undo?.Dispose();
			foreach (string item9 in tempFiles)
			{
				try
				{
					File.Delete(item9);
				}
				catch
				{
				}
			}
			try
			{
				if (Directory.Exists(workDir))
				{
					Directory.Delete(workDir, recursive: true);
				}
			}
			catch
			{
			}
		}
		void P(string phase, int pct)
		{
			ctx.Progress?.Invoke(phase, pct, Loc.T("progress.fxWorkshop." + phase));
		}
		string Phys(string tp)
		{
			return Path.Combine(workDir, "patch_files", tp.Replace('/', Path.DirectorySeparatorChar));
		}
	}

	public static Task<FxApplyOutcome> RemoveAsync(IEnumerable<string> parts, FxContext ctx)
	{
		FxInstalled fxInstalled = FxState.ReadInstalled();
		if (fxInstalled == null)
		{
			return Task.FromResult(new FxApplyOutcome
			{
				Success = true,
				Nothing = true,
				Message = Loc.T("error.fxWorkshop.nothingInstalled")
			});
		}
		return ApplyAsync(FxDoc.Parse(fxInstalled.Doc, lab: true).Without(parts.Where(FxParts.IsPart)), ctx);
	}

	public static List<string> YieldParts(IEnumerable<string> parts)
	{
		FxInstalled fxInstalled = FxState.ReadInstalled();
		if (fxInstalled == null)
		{
			return new List<string>();
		}
		FxDoc fxDoc = FxDoc.Parse(fxInstalled.Doc, lab: true);
		List<string> list = parts.Where(FxParts.IsPart).Intersect(fxDoc.Parts(), StringComparer.Ordinal).ToList();
		if (list.Count == 0)
		{
			return list;
		}
		fxDoc = fxDoc.Without(list);
		fxInstalled.Doc = FxDoc.ToJson(fxDoc);
		fxInstalled.DocHash = FxDoc.Hash(fxDoc);
		fxInstalled.Parts = fxDoc.Parts();
		if (list.Contains("blood"))
		{
			fxInstalled.Blood = null;
		}
		FxState.WriteInstalled(fxInstalled);
		return list;
	}

	public static Task<FxApplyOutcome> HealAsync(FxContext ctx)
	{
		FxInstalled fxInstalled = FxState.ReadInstalled();
		return ApplyAsync((fxInstalled != null) ? FxDoc.Parse(fxInstalled.Doc, lab: true) : new FxDoc(), ctx, heal: true);
	}

	public static Task<FxApplyOutcome> ReapplyAsync(FxContext ctx)
	{
		FxInstalled fxInstalled = FxState.ReadInstalled();
		if (fxInstalled == null)
		{
			if (ctx.Ammo == null && ctx.LampFx == null)
			{
				return Task.FromResult(new FxApplyOutcome
				{
					Success = true,
					Nothing = true
				});
			}
			return ApplyAsync(new FxDoc(), ctx);
		}
		return ApplyAsync(FxDoc.Parse(fxInstalled.Doc, lab: true), ctx);
	}

	private static void SaveInstalled(FxDoc doc, FxPrepared p, FxLiveBase live, Dictionary<string, FxFileRecord> records)
	{
		if (doc.IsEmpty && p.Ammo == null && p.LampFx == null)
		{
			FxState.DeleteInstalled();
			FxJournal.DeleteAll();
			return;
		}
		FxInstalled fxInstalled = new FxInstalled
		{
			Doc = FxDoc.ToJson(doc),
			DocHash = p.DocHash,
			At = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
			GameBuild = live.GameBuild,
			Parts = doc.Parts(),
			SlotOf = new Dictionary<string, string>(p.SlotOf),
			CoresSig = p.CoresSig,
			Files = records,
			MetaJournal = p.MetaJournal,
			MuzzleJournal = p.MuzzleJournal,
			KillJournal = p.Kill.Journal,
			VsJournal = (p.Vs?.Journal ?? new List<FxVsJournalEntry>()),
			Blood = ((doc.Blood == null) ? null : new FxBloodRecord
			{
				Mode = doc.Blood.Mode,
				DonorReduxId = doc.Blood.Donor?.ReduxId,
				DonorVersionId = doc.Blood.Donor?.VersionId,
				Name = doc.Blood.Donor?.Name
			}),
			Ammo = p.Ammo?.Json(),
			LampFx = p.LampFx?.Json()
		};
		FxState.WriteInstalled(fxInstalled);
		FxJournal.Prune(fxInstalled);
	}

	private static string PartOf(string path, FxPrepared p)
	{
		string text = FxLiveBase.Norm(path);
		if (text == FxLiveBase.Norm("common/data/effects/bloodfx.dat"))
		{
			return "blood";
		}
		if (p.HudBase.ContainsKey(text) || p.HudRestore.ContainsKey(text))
		{
			return "ammoHud";
		}
		if (p.SignBase.ContainsKey(text) || p.SignRestore.ContainsKey(text))
		{
			if (p.Doc.KillSign != null)
			{
				return "killSign";
			}
			return "ammo";
		}
		if (FxKillWriter.IsModsPath(text))
		{
			return "kill";
		}
		if (text == FxLiveBase.Norm("common/data/visualsettings.dat"))
		{
			if (p.Doc.ScreenHits == null)
			{
				return "kill";
			}
			return "screenHits";
		}
		if (text == FxLiveBase.Norm("x64/textures/graphics.ytd"))
		{
			return "screenHits";
		}
		if (FxPlanner.IsCorePath(text))
		{
			if (p.Slots.Count <= 0)
			{
				if (p.Doc.Blood == null)
				{
					if (p.Doc.Fire == null)
					{
						if (p.LampFx == null)
						{
							if (p.Doc.Muzzle == null)
							{
								return "tracers";
							}
							return "muzzle";
						}
						return "lampFx";
					}
					return "fire";
				}
				return "blood";
			}
			return "tracers";
		}
		if (p.Doc.Tracers == null && p.Doc.Muzzle != null && p.MuzzleWants.ContainsKey(text))
		{
			return "muzzle";
		}
		return "tracers";
	}

	private static async Task<List<KeyValuePair<string, byte[]>>> BuildKillSignAsync(FxDoc doc, FxPrepared p, FxToolBox tools, Action progress)
	{
		List<KeyValuePair<string, byte[]>> res = new List<KeyValuePair<string, byte[]>>();
		if (p.SignBase.Count == 0 && p.SignRestore.Count == 0)
		{
			if (doc.KillSign != null && p.SignImageMissing)
			{
				throw new FxException("killSignImageMissing");
			}
			if (doc.KillSign != null)
			{
				throw new FxException("killSignNoReticle");
			}
			return res;
		}
		progress();
		string key;
		byte[] value;
		foreach (KeyValuePair<string, byte[]> item in p.SignRestore)
		{
			item.Deconstruct(out key, out value);
			string key2 = key;
			byte[] value2 = value;
			res.Add(new KeyValuePair<string, byte[]>(key2, value2));
		}
		FxKillSignPart part = doc.KillSign;
		List<KeyValuePair<string, byte[]>> list = p.SignBase.Where((KeyValuePair<string, byte[]> kv) => !p.SignUpToDate.Contains(kv.Key)).ToList();
		if (list.Count == 0)
		{
			return res;
		}
		foreach (KeyValuePair<string, byte[]> item2 in list)
		{
			item2.Deconstruct(out key, out value);
			string path = key;
			byte[] baseBytes = value;
			byte[] array = await tools.BuildAsync(p.SignKeys[path], "killSignNoTools", (string java, string jar) => FxKillSignBuilder.BuildWithFfdec(baseBytes, part, java, jar), () => FxHudPrimary.TryKillSign(baseBytes, part));
			byte[] array2 = p.LiveBytes(path);
			if (array2 == null || !(FxJournal.Sha(array2) == FxJournal.Sha(array)))
			{
				res.Add(new KeyValuePair<string, byte[]>(path, array));
			}
		}
		Console.WriteLine($"[FxInstall] {((part != null) ? "знак на килле" : "прежний счётчик патронов снимается")}: копий прицела {p.SignBase.Count}, пишется {res.Count}");
		return res;
	}

	private static async Task<List<KeyValuePair<string, byte[]>>> BuildAmmoHudAsync(FxDoc doc, FxPrepared p, FxToolBox tools, Action progress)
	{
		List<KeyValuePair<string, byte[]>> res = new List<KeyValuePair<string, byte[]>>();
		if (p.Ammo != null && p.HudBase.Count == 0)
		{
			throw new FxException("ammoNoHud");
		}
		if (doc.KillSign != null && p.HudBase.Count == 0)
		{
			throw new FxException("killSignNoHud");
		}
		if (p.HudBase.Count == 0 && p.HudRestore.Count == 0)
		{
			return res;
		}
		progress();
		string key;
		byte[] value;
		foreach (KeyValuePair<string, byte[]> item in p.HudRestore)
		{
			item.Deconstruct(out key, out value);
			string key2 = key;
			byte[] value2 = value;
			res.Add(new KeyValuePair<string, byte[]>(key2, value2));
		}
		List<KeyValuePair<string, byte[]>> list = p.HudBase.Where((KeyValuePair<string, byte[]> kv) => !p.HudUpToDate.Contains(kv.Key)).ToList();
		List<FxKillSignFrame> frames = ((doc.KillSign == null || list.Count == 0) ? null : (FxKillSignStore.LoadFrames(doc.KillSign.Image) ?? throw new FxException("killSignImageMissing")));
		foreach (KeyValuePair<string, byte[]> item2 in list)
		{
			item2.Deconstruct(out key, out value);
			string path = key;
			byte[] baseBytes = value;
			bool flag = p.StripOnly.Contains(path);
			FxAmmoPart ammo = (flag ? null : p.Ammo);
			FxKillSignPart sign = (flag ? null : doc.KillSign);
			byte[] array = await tools.BuildAsync(p.HudKeys[path], "ammoNoTools", (string java, string jar) => FxAmmoHud.BuildWithFfdec(baseBytes, ammo, java, jar, sign, frames), () => FxHudPrimary.TryHud(baseBytes, ammo, sign));
			byte[] array2 = p.LiveBytes(path);
			if (array2 == null || !(FxJournal.Sha(array2) == FxJournal.Sha(array)))
			{
				res.Add(new KeyValuePair<string, byte[]>(path, array));
			}
		}
		Console.WriteLine($"[FxInstall] HUD: патроны у прицела {((p.Ammo != null) ? "да" : "нет")}, знак на килле {((doc.KillSign != null) ? "да" : "нет")}: копий HUD {p.HudBase.Count + p.HudRestore.Count}, пишется {res.Count}");
		return res;
	}

	internal static void DropQualityArchiveOverlays(LiveFxWorkspace.Staged st, string workDir)
	{
		HashSet<string> q = new HashSet<string>(TracerCoreResolver.QualityArchives, StringComparer.OrdinalIgnoreCase);
		q.ExceptWith(st.Restored);
		int num = st.Manifest.Actions.RemoveAll((PatchAction a) => q.Contains(FxLiveBase.Norm(a.TargetPath)));
		foreach (string item in st.Original.Keys.Where((string x) => q.Contains(FxLiveBase.Norm(x))).ToList())
		{
			st.Original.Remove(item);
			try
			{
				File.Delete(Path.Combine(workDir, "patch_files", item.Replace('/', Path.DirectorySeparatorChar)));
			}
			catch
			{
			}
		}
		if (num > 0)
		{
			st.Cores = Math.Max(0, st.Cores - num);
			Console.WriteLine($"[FxInstall] архив качества частиц в оверлеях content.xml: пропущен ({num})");
		}
	}

	private static string BloodCacheDir(string key)
	{
		return Path.Combine(FxState.CacheDir, "blood_" + key);
	}

	private static Dictionary<string, string> StagedShas(LiveFxWorkspace.Staged st, string workDir)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (PatchAction action in st.Manifest.Actions)
		{
			if (action.Type != ActionType.Delete && !string.IsNullOrWhiteSpace(action.SourcePath))
			{
				string path = Path.Combine(workDir, action.SourcePath.Replace('/', Path.DirectorySeparatorChar));
				if (File.Exists(path))
				{
					dictionary[FxLiveBase.Norm(action.TargetPath)] = LiveFxWorkspace.Sha(File.ReadAllBytes(path));
				}
			}
		}
		return dictionary;
	}

	private static string BloodCacheKey(LiveFxWorkspace.Staged st, string workDir, FxBloodDonor? donor)
	{
		StringBuilder stringBuilder = new StringBuilder("blood1|");
		stringBuilder.Append(donor?.ReduxId).Append('|').Append(donor?.VersionId)
			.Append('|');
		foreach (var (value, value2) in StagedShas(st, workDir).OrderBy((KeyValuePair<string, string> kv) => kv.Key, StringComparer.Ordinal))
		{
			stringBuilder.Append(value).Append('=').Append(value2)
				.Append(';');
		}
		return LiveFxWorkspace.Sha(Encoding.UTF8.GetBytes(stringBuilder.ToString())).Substring(0, 32);
	}

	private static bool TryLoadBloodCache(string key, LiveFxWorkspace.Staged st, string workDir)
	{
		try
		{
			string dir = BloodCacheDir(key);
			string path = Path.Combine(dir, "paths.txt");
			if (!File.Exists(path) || DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > BloodCacheTtl)
			{
				return false;
			}
			List<(string, string)> list = (from l in File.ReadAllLines(path)
				where l.Length > 0
				select l).ToList().Select((string item, int i) => (tp: item, file: Path.Combine(dir, i + ".bin"))).ToList();
			if (list.Count == 0 || list.Any(((string tp, string file) f) => !File.Exists(f.file)))
			{
				return false;
			}
			foreach (var (tp, path2) in list)
			{
				Stage(st, workDir, tp, File.ReadAllBytes(path2));
			}
			Console.WriteLine($"[FxInstall] кровь из кеша: файлов {list.Count}");
			return true;
		}
		catch (Exception ex)
		{
			Console.WriteLine("[FxInstall] кеш крови не прочитан: " + ex.Message);
			return false;
		}
	}

	private static void SaveBloodCache(string key, LiveFxWorkspace.Staged st, string workDir, Dictionary<string, string> before)
	{
		try
		{
			List<string> list = (from kv in StagedShas(st, workDir)
				where !before.TryGetValue(kv.Key, out string value) || value != kv.Value
				select kv.Key).ToList();
			if (list.Count == 0)
			{
				return;
			}
			string text = BloodCacheDir(key);
			if (Directory.Exists(text))
			{
				Directory.Delete(text, recursive: true);
			}
			Directory.CreateDirectory(text);
			for (int num = 0; num < list.Count; num++)
			{
				File.Copy(Path.Combine(workDir, "patch_files", list[num].Replace('/', Path.DirectorySeparatorChar)), Path.Combine(text, num + ".bin"));
			}
			File.WriteAllLines(Path.Combine(text, "paths.txt"), list);
			foreach (DirectoryInfo item in (from d in new DirectoryInfo(FxState.CacheDir).GetDirectories("blood_*")
				orderby d.LastWriteTimeUtc descending
				select d).Skip(4))
			{
				try
				{
					item.Delete(recursive: true);
				}
				catch
				{
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[FxInstall] кеш крови не сохранён: " + ex.Message);
		}
	}

	private static void ApplyHitTune(LiveFxWorkspace.Staged st, string workDir, FxContext ctx, FxHitTune? tune, FxPrepared p)
	{
		string path = Path.Combine(workDir, "patch_files", "common/data/effects/bloodfx.dat".Replace('/', Path.DirectorySeparatorChar));
		FxHitTunePlan plan = null;
		string bloodBefore = null;
		if (tune != null)
		{
			if (!File.Exists(path))
			{
				throw new FxException("blood", ("message", "bloodfx.dat"));
			}
			bloodBefore = Encoding.Latin1.GetString(File.ReadAllBytes(path));
			plan = FxHitTunePlan.Make(bloodBefore, tune);
			foreach (string note in plan.Notes)
			{
				Console.WriteLine("[FxHit] " + note);
			}
			using (FxCloneBudget.Begin(p.CloneBudget))
			{
				FxCloneBudget.Reserve("hit", FxCloneBudget.Used(plan));
			}
		}
		List<FxHitClone> clones = plan?.Clones ?? new List<FxHitClone>();
		p.HitExpect.Clear();
		p.HitTextures.Clear();
		p.HitTuneRan = true;
		TracerBuilderService.GraftBaseCores(st.Manifest, workDir, ctx.GtaRoot, useCleanBaseline: false, null, (byte[] core, string tp) =>
		{
			ctx.Cancel.ThrowIfCancellationRequested();
			Stopwatch stopwatch = Stopwatch.StartNew();
			byte[] array;
			FxHitTuneReport report;
			if (FxStructShadow.TryHitPrimary(tp, core, bloodBefore, tune, out byte[] res, out FxHitTuneReport rep))
			{
				array = res;
				report = rep;
			}
			else
			{
				try
				{
					array = FxHitTuneBuilder.Build(core, clones, FxState.CacheDir, tp, out report);
				}
				catch (Exception ex) when (!(ex is OperationCanceledException))
				{
					FxStructShadow.Hit(tp, core, bloodBefore, tune, plan?.BloodText, null, null, ex.Message, stopwatch.ElapsedMilliseconds);
					throw;
				}
				FxStructShadow.Hit(tp, core, bloodBefore, tune, plan?.BloodText, array, report, null, stopwatch.ElapsedMilliseconds);
			}
			lock (p.HitExpect)
			{
				p.HitExpect[FxLiveBase.Norm(tp)] = report.Built.ToList();
				foreach (var (key, value) in report.Greys)
				{
					p.HitTextures[key] = value;
				}
				return array;
			}
		}, null, null, "fx-hit");
		st.Manifest.Actions.RemoveAll((PatchAction a) => a.Type == ActionType.Delete);
		if (plan != null)
		{
			Stage(st, workDir, "common/data/effects/bloodfx.dat", Encoding.Latin1.GetBytes(plan.BloodText));
		}
	}

	private static async Task LoadFireDonorsAsync(FxContext ctx, FxPrepared p)
	{
		p.FireDonors.Clear();
		List<FxBloodDonor> list = p.Doc.Fire?.Targets.Values.Select((FxFireLook t) => t.Donor).Where((FxBloodDonor fxBloodDonor) => fxBloodDonor != null).GroupBy((FxBloodDonor d2) => FxFireBuilder.DonorKey(d2))
			.Select((IGrouping<string, FxBloodDonor> g) => g.First())
			.ToList() ?? new List<FxBloodDonor>();
		foreach (FxBloodDonor d in list)
		{
			ctx.Cancel.ThrowIfCancellationRequested();
			byte[] array = ((ctx.FireDonor == null) ? null : (await ctx.FireDonor(d)));
			byte[] array2 = array;
			if (array2 == null)
			{
				string text = FxVanillaTable.CleanUpdateRpf();
				if (text != null)
				{
					array2 = PatchCustomizationSupport.GetBytesFromArchiveExactPath(text, LiveFxWorkspace.CorePaths[0]);
				}
			}
			if (array2 == null)
			{
				throw new FxException("fireDonorCore", ("message", d.Name));
			}
			if (FxYptXml.ResourceVersion(array2) != 68)
			{
				throw new FxException("fireDonorCore", ("message", d.Name + ": не Legacy"));
			}
			p.FireDonors[FxFireBuilder.DonorKey(d)] = array2;
		}
	}

	private static void ApplyFire(LiveFxWorkspace.Staged st, string workDir, FxContext ctx, FxPrepared p)
	{
		p.FireExpect.Clear();
		p.FireTextures.Clear();
		TracerBuilderService.GraftBaseCores(st.Manifest, workDir, ctx.GtaRoot, useCleanBaseline: false, null, (byte[] core, string tp) =>
		{
			ctx.Cancel.ThrowIfCancellationRequested();
			Stopwatch stopwatch = Stopwatch.StartNew();
			byte[] array;
			FxFireReport report;
			if (FxStructShadow.TryFirePrimary(tp, core, p.FireOrders, p.FireDonors, p.Live.ExplosionFx, out byte[] res, out FxFireReport rep))
			{
				array = res;
				report = rep;
			}
			else
			{
				try
				{
					array = FxFireBuilder.Build(core, p.FireOrders, p.FireDonors, FxState.CacheDir, tp, out report);
				}
				catch (Exception ex) when (!(ex is OperationCanceledException))
				{
					FxStructShadow.Fire(tp, core, p.FireOrders, p.FireDonors, p.Live.ExplosionFx, null, null, ex.Message, stopwatch.ElapsedMilliseconds);
					throw;
				}
				FxStructShadow.Fire(tp, core, p.FireOrders, p.FireDonors, p.Live.ExplosionFx, array, report, null, stopwatch.ElapsedMilliseconds);
			}
			lock (p.FireExpect)
			{
				p.FireExpect[FxLiveBase.Norm(tp)] = report.Built.ToList();
				string value;
				string key;
				foreach (KeyValuePair<string, string> grey in report.Greys)
				{
					grey.Deconstruct(out value, out key);
					string key2 = value;
					string value2 = key;
					p.FireTextures[key2] = value2;
				}
				foreach (KeyValuePair<string, string> donorTexture in report.DonorTextures)
				{
					donorTexture.Deconstruct(out key, out value);
					string key3 = key;
					string value3 = value;
					p.FireTextures[key3] = value3;
				}
				return array;
			}
		}, null, null, "fx-fire");
		st.Manifest.Actions.RemoveAll((PatchAction a) => a.Type == ActionType.Delete);
	}

	private static void ApplyLampFx(LiveFxWorkspace.Staged st, string workDir, FxContext ctx, FxPrepared p)
	{
		p.LampFxExpect.Clear();
		TracerBuilderService.GraftBaseCores(st.Manifest, workDir, ctx.GtaRoot, useCleanBaseline: false, null, (byte[] core, string tp) =>
		{
			ctx.Cancel.ThrowIfCancellationRequested();
			Stopwatch stopwatch = Stopwatch.StartNew();
			byte[] array;
			FxLampFxReport report;
			if (FxStructShadow.TryLampPrimary(tp, core, p.LampFx, p.LampFxImage, out byte[] res, out FxLampFxReport rep))
			{
				array = res;
				report = rep;
			}
			else
			{
				try
				{
					array = FxLampFxBuilder.Build(core, p.LampFx, p.LampFxImage, FxState.CacheDir, tp, out report);
				}
				catch (Exception ex) when (!(ex is OperationCanceledException))
				{
					FxStructShadow.Lamp(tp, core, p.LampFx, p.LampFxImage, null, null, ex.Message, stopwatch.ElapsedMilliseconds);
					throw;
				}
				FxStructShadow.Lamp(tp, core, p.LampFx, p.LampFxImage, array, report, null, stopwatch.ElapsedMilliseconds);
			}
			lock (p.LampFxExpect)
			{
				p.LampFxExpect[FxLiveBase.Norm(tp)] = report.Built;
				return array;
			}
		}, null, null, "fx-lamp");
		st.Manifest.Actions.RemoveAll((PatchAction a) => a.Type == ActionType.Delete);
		if (p.LampFx != null && !p.LampFxExpect.Values.Any((bool b) => b))
		{
			throw new FxException("lampFxNoBase");
		}
	}

	private static void ApplyMuzzle(LiveFxWorkspace.Staged st, string workDir, FxContext ctx, FxPrepared p)
	{
		p.MuzzleExpect.Clear();
		p.MuzzleTextures.Clear();
		TracerBuilderService.GraftBaseCores(st.Manifest, workDir, ctx.GtaRoot, useCleanBaseline: false, null, (byte[] core, string tp) =>
		{
			ctx.Cancel.ThrowIfCancellationRequested();
			byte[] result = FxMuzzleBuilder.Build(core, p.MuzzleOrders, FxState.CacheDir, tp, out FxMuzzleReport report);
			lock (p.MuzzleExpect)
			{
				p.MuzzleExpect[FxLiveBase.Norm(tp)] = report.Built.ToList();
				foreach (var (key, value) in report.Greys)
				{
					p.MuzzleTextures[key] = value;
				}
				return result;
			}
		}, null, null, "fx-muzzle");
		st.Manifest.Actions.RemoveAll((PatchAction a) => a.Type == ActionType.Delete);
	}

	private static void Stage(LiveFxWorkspace.Staged st, string workDir, string tp, byte[] bytes)
	{
		string text = Path.Combine(workDir, "patch_files", tp.Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		File.WriteAllBytes(text, bytes);
		PatchCustomizationSupport.UpsertPatchAction(st.Manifest, workDir, new PatchWorkspaceFile
		{
			TargetPath = tp,
			PhysicalPath = text,
			ActionType = ActionType.Replace
		});
	}

	private static string Temp(byte[] bytes, string ext)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_fxorig_" + Guid.NewGuid().ToString("N") + ext);
		File.WriteAllBytes(text, bytes);
		return text;
	}

	private static void CheckDisk(string updateRpf, long snapshotBytes, long writeBytes)
	{
		try
		{
			long num = 2 * writeBytes + snapshotBytes + 67108864;
			string pathRoot = Path.GetPathRoot(Path.GetFullPath(updateRpf));
			if (!string.IsNullOrEmpty(pathRoot))
			{
				long availableFreeSpace = new DriveInfo(pathRoot).AvailableFreeSpace;
				if (availableFreeSpace < num)
				{
					throw new FxException("diskSpace", ("need", Gb(num)), ("free", Gb(availableFreeSpace)));
				}
			}
		}
		catch (FxException)
		{
			throw;
		}
		catch
		{
		}
	}

	private static string Gb(long b)
	{
		return ((double)b / 1024.0 / 1024.0 / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " ГБ";
	}

	private static void Undo(RpfUndoLog undo)
	{
		try
		{
			undo.Rollback();
		}
		catch (Exception ex)
		{
			Console.WriteLine("[FxInstall] откат не удался: " + ex.Message);
			throw new FxException("rollbackFailed");
		}
	}
}
