using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.System;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public sealed class OptimizationModApplyService
{
	public sealed record Outcome(bool Success, string? ErrorMessage, IReadOnlyList<string> Changed, IReadOnlyList<string> Skipped, int ArchivesTouched, IReadOnlyList<Note>? Notes = null);

	public enum NoteKind
	{
		FileMissing,
		KeysMissing,
		Unreadable,
		ParticlesMissing,
		ParticlesPartlyMissing,
		ParticlesUnreadable,
		NoBaseline
	}

	public sealed record Note(string GroupKey, NoteKind Kind, string TargetPath, int Count = 1);

	public delegate Task<byte[]?> BaselineFetcher(string archive, string targetPath, CancellationToken ct);

	private sealed class PatchAssembly
	{
		private readonly string _dir;

		private readonly string _filesDir;

		private readonly List<PatchAction> _actions = new List<PatchAction>();

		private readonly HashSet<string> _targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
		{
			WriteIndented = true,
			PropertyNameCaseInsensitive = true,
			Converters = { (JsonConverter)new JsonStringEnumConverter() }
		};

		public int Count => _actions.Count;

		public PatchAssembly(string dir)
		{
			_dir = dir;
			_filesDir = Path.Combine(dir, "patch_files");
			Directory.CreateDirectory(_filesDir);
		}

		public bool Has(string target)
		{
			return _targets.Contains(target);
		}

		public void AddBytes(string target, byte[] bytes, ActionType type = ActionType.Replace)
		{
			string path = Path.Combine(_filesDir, target.Replace('/', Path.DirectorySeparatorChar));
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllBytes(path, bytes);
			_actions.Add(new PatchAction
			{
				Type = type,
				TargetPath = target,
				SourcePath = "patch_files/" + target,
				Size = bytes.Length,
				Sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
				IsWholeReplaceNestedRpf = false
			});
			_targets.Add(target);
		}

		public void AddDelete(string target)
		{
			_actions.Add(new PatchAction
			{
				Type = ActionType.Delete,
				TargetPath = target,
				SourcePath = "",
				Size = 0L,
				Sha256 = ""
			});
			_targets.Add(target);
		}

		public void Absorb(string patchDir)
		{
			foreach (PatchAction item in JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(Path.Combine(patchDir, "manifest.json")), JsonOpts)?.Actions ?? new List<PatchAction>())
			{
				if (item.Type != ActionType.Delete)
				{
					string sourceFileName = Path.Combine(patchDir, item.SourcePath.Replace('/', Path.DirectorySeparatorChar));
					string text = Path.Combine(_filesDir, item.TargetPath.Replace('/', Path.DirectorySeparatorChar));
					Directory.CreateDirectory(Path.GetDirectoryName(text));
					File.Copy(sourceFileName, text, overwrite: true);
					item.SourcePath = "patch_files/" + item.TargetPath;
				}
				_actions.Add(item);
				_targets.Add(item.TargetPath);
			}
		}

		public string Write()
		{
			DiffManifest value = new DiffManifest
			{
				ReduxName = "optimization",
				ParsedAt = DateTime.UtcNow,
				TotalPatchSize = _actions.Sum((PatchAction a) => a.Size),
				Actions = _actions
			};
			File.WriteAllText(Path.Combine(_dir, "manifest.json"), JsonSerializer.Serialize(value, JsonOpts));
			return _dir;
		}
	}

	private readonly string _gtaRoot;

	private readonly Func<string, IRpfPatchInjector> _injectorFactory;

	private readonly Func<string, string, string?> _cleanText;

	private readonly BaselineFetcher? _baseline;

	private readonly PtfxSeedJournal _seedJournal;

	private static string InteriorNamesCachePath => Path.Combine(AppDataRoot.DefaultCacheRoot, "interior-names.txt");

	internal static string InteriorVanillaCacheDir => Path.Combine(AppDataRoot.DefaultCacheRoot, "interiors-vanilla");

	public OptimizationModApplyService(string gtaRoot, Func<string, IRpfPatchInjector>? injectorFactory = null, Func<string, string, string?>? cleanTextReader = null, BaselineFetcher? baseline = null, PtfxSeedJournal? seedJournal = null)
	{
		_gtaRoot = gtaRoot;
		_injectorFactory = injectorFactory ?? ((Func<string, IRpfPatchInjector>)((string root) => new RpfPatchInjector(root)));
		_cleanText = cleanTextReader ?? new Func<string, string, string>(ReadFromArchive);
		_baseline = baseline;
		_seedJournal = seedJournal ?? new PtfxSeedJournal(PtfxSeedJournal.DefaultPath);
	}

	private async Task<byte[]?> BaselineBytesAsync(string archive, string target, IReadOnlyDictionary<string, string>? cleanSourceFor, CancellationToken ct)
	{
		if (_baseline != null)
		{
			try
			{
				byte[] array = await _baseline(archive, target, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (array != null && array.Length > 0)
				{
					return array;
				}
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch
			{
			}
		}
		if (cleanSourceFor != null && cleanSourceFor.TryGetValue(archive, out string value) && File.Exists(value))
		{
			return PatchCustomizationSupport.TryExtractLiveFileBytes(value, target);
		}
		return null;
	}

	private async Task<string?> BaselineTextAsync(string archive, string target, IReadOnlyDictionary<string, string>? cleanSourceFor, CancellationToken ct)
	{
		if (_baseline != null)
		{
			try
			{
				byte[] array = await _baseline(archive, target, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (array != null && array.Length > 0)
				{
					return Encoding.Latin1.GetString(array);
				}
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch
			{
			}
		}
		if (cleanSourceFor != null && cleanSourceFor.TryGetValue(archive, out string value) && File.Exists(value))
		{
			return _cleanText(value, target);
		}
		return null;
	}

	private async Task<Outcome?> ApplyInteriorsAsync(IReadOnlyList<(OptimizationFileEdit Edit, string Group)> edits, List<string> changed, List<string> skipped, CancellationToken ct)
	{
		List<IGrouping<string, (OptimizationFileEdit, string)>> list = edits.GroupBy(((OptimizationFileEdit Edit, string Group) x) => x.Edit.TargetPath, StringComparer.OrdinalIgnoreCase).ToList();
		foreach (IGrouping<string, (OptimizationFileEdit, string)> item in list)
		{
			List<string> list2 = item.Select(((OptimizationFileEdit Edit, string Group) x) => x.Group).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			if (list2.Count > 1)
			{
				return new Outcome(Success: false, Loc.T("error.optMod.interiorGroupsConflict", ("file", item.Key), ("groups", string.Join("' " + Loc.T("misc.listAnd") + " '", list2))), changed, skipped, 0);
			}
		}
		string work = Path.Combine(Path.GetTempPath(), "mg-interiors-" + Guid.NewGuid().ToString("N"));
		try
		{
			List<string> names = list.Select((IGrouping<string, (OptimizationFileEdit Edit, string Group)> g) => g.Key).ToList();
			InteriorPatchBuilder.Result built = await Task.Run(() => InteriorPatchBuilder.Build(_gtaRoot, work, names, InteriorNamesCachePath, InteriorVanillaCacheDir), ct).ConfigureAwait(continueOnCapturedContext: false);
			changed.AddRange(built.Changed);
			skipped.AddRange(built.Skipped);
			if (!built.Success)
			{
				return new Outcome(Success: false, built.ErrorMessage ?? Loc.T("error.optMod.interiorsBuildFailed"), changed, skipped, 0);
			}
			if (built.PatchDirectory == null)
			{
				return null;
			}
			IRpfPatchInjector injector = _injectorFactory(_gtaRoot);
			if (!(await Task.Run(() => injector.InjectPatch(built.PatchDirectory), ct).ConfigureAwait(continueOnCapturedContext: false)))
			{
				return new Outcome(Success: false, injector.LastError ?? Loc.T("error.optMod.interiorsInjectFailed"), changed, skipped, 0);
			}
			return null;
		}
		finally
		{
			try
			{
				if (Directory.Exists(work))
				{
					Directory.Delete(work, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	private static string? ReadFromArchive(string archivePath, string targetPath)
	{
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(archivePath);
		return ModTextPatchBuilder.TryReadText(rageArchiveWrapper.Root, targetPath);
	}

	public async Task<Outcome> ApplyAsync(IReadOnlyList<OptimizationApplyService.Selection> selections, OptimizationCatalog catalog, IReadOnlyDictionary<string, string>? cleanSourceFor = null, CancellationToken ct = default(CancellationToken))
	{
		List<string> changed = new List<string>();
		List<string> skipped = new List<string>();
		List<Note> notes = new List<Note>();
		Dictionary<string, Dictionary<string, Dictionary<string, (string Value, string Group)>>> byArchive = new Dictionary<string, Dictionary<string, Dictionary<string, (string, string)>>>(StringComparer.OrdinalIgnoreCase);
		List<OptimizationGroup> list = new List<OptimizationGroup>();
		List<(OptimizationFileEdit Edit, string Group)> interiors = new List<(OptimizationFileEdit, string)>();
		List<(OptimizationFileEdit Edit, string Group)> ptfxCulls = new List<(OptimizationFileEdit, string)>();
		List<(string Archive, string Target, string Group)> binaryRestores = new List<(string, string, string)>();
		List<(string Archive, string Target, string Group)> interiorRemovals = new List<(string, string, string)>();
		Dictionary<string, HashSet<string>> restoreNames = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
		foreach (OptimizationApplyService.Selection selection in selections)
		{
			ct.ThrowIfCancellationRequested();
			OptimizationGroup optimizationGroup = catalog.Find(selection.GroupKey);
			if ((object)optimizationGroup == null)
			{
				return Fail(Loc.T("error.opt.groupNotInCatalog", ("groupKey", selection.GroupKey)));
			}
			if (!optimizationGroup.Methods.Contains("mod", StringComparer.OrdinalIgnoreCase))
			{
				continue;
			}
			if (!optimizationGroup.Enabled)
			{
				skipped.Add("группа '" + optimizationGroup.Key + "' отключена");
				continue;
			}
			int? optionIdx = selection.OptionIdx;
			if (optionIdx.HasValue)
			{
				int valueOrDefault = optionIdx.GetValueOrDefault();
				OptimizationOption optimizationOption = optimizationGroup.OptionAt(valueOrDefault);
				if ((object)optimizationOption == null)
				{
					return Fail(Loc.T("error.opt.groupVariantMissing", ("key", optimizationGroup.Key), ("idx", valueOrDefault)));
				}
				PlanBinaryReverts(optimizationGroup, optimizationOption);
				foreach (OptimizationFileEdit fileEdit in optimizationOption.FileEdits)
				{
					if (fileEdit.IsInterior)
					{
						interiors.Add((fileEdit, optimizationGroup.Key));
						continue;
					}
					if (fileEdit.IsPtfxCull)
					{
						ptfxCulls.Add((fileEdit, optimizationGroup.Key));
						continue;
					}
					string text = AddEdit(fileEdit, optimizationGroup.Key);
					if (text == null)
					{
						continue;
					}
					return Fail(text);
				}
			}
			else
			{
				list.Add(optimizationGroup);
				PlanBinaryReverts(optimizationGroup, null);
			}
		}
		if (list.Count > 0)
		{
			var (list2, message) = await ResolveResetsAsync(list, cleanSourceFor, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (list2 == null)
			{
				return Fail(message);
			}
			foreach (var item5 in list2)
			{
				OptimizationFileEdit item = item5.Item1;
				string item2 = item5.Item2;
				string text2 = AddEdit(item, item2);
				if (text2 != null)
				{
					return Fail(text2);
				}
			}
		}
		int touched = 0;
		if (interiors.Count > 0)
		{
			Outcome outcome = await ApplyInteriorsAsync(interiors, changed, skipped, ct).ConfigureAwait(continueOnCapturedContext: false);
			if ((object)outcome != null)
			{
				return outcome;
			}
			touched = 1;
		}
		Dictionary<string, List<string>> overlayCores = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
		foreach (IGrouping<(string, string), (OptimizationFileEdit, string)> item6 in (from x in ptfxCulls
			group x by (Archive: x.Edit.Archive.ToLowerInvariant(), Group: x.Group.ToLowerInvariant())).ToList())
		{
			string value = string.Join(",", item6.SelectMany(((OptimizationFileEdit Edit, string Group) x) => PtfxEffectCuller.ParseNames(x.Edit.Value)).Distinct(StringComparer.OrdinalIgnoreCase));
			(OptimizationFileEdit Edit, string Group) first = item6.First();
			foreach (string core in OverlayCores(first.Edit.Archive))
			{
				if (!ptfxCulls.Any(((OptimizationFileEdit Edit, string Group) x) => SameTarget(x.Edit.Archive, x.Edit.TargetPath, first.Edit.Archive, core)))
				{
					ptfxCulls.Add((first.Edit with
					{
						TargetPath = core,
						Value = value
					}, first.Group));
				}
			}
		}
		foreach (IGrouping<(string, string), (string, string, string)> item7 in (from x in binaryRestores
			group x by (Archive: x.Archive.ToLowerInvariant(), Group: x.Group.ToLowerInvariant())).ToList())
		{
			(string Archive, string Target, string Group) first2 = item7.First();
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var item8 in item7)
			{
				if (restoreNames.TryGetValue(item8.Item1 + "|" + item8.Item2, out HashSet<string> value2))
				{
					hashSet.UnionWith(value2);
				}
			}
			if (hashSet.Count == 0)
			{
				continue;
			}
			foreach (string core2 in OverlayCores(first2.Archive))
			{
				if (!binaryRestores.Any(((string Archive, string Target, string Group) x) => SameTarget(x.Archive, x.Target, first2.Archive, core2)))
				{
					binaryRestores.Add((first2.Archive, core2, first2.Group));
					restoreNames[first2.Archive + "|" + core2] = hashSet;
				}
			}
		}
		foreach (IGrouping<string, (OptimizationFileEdit, string)> item9 in ptfxCulls.GroupBy(((OptimizationFileEdit Edit, string Group) x) => x.Edit.Archive + "|" + x.Edit.TargetPath, StringComparer.OrdinalIgnoreCase))
		{
			List<string> list3 = item9.Select(((OptimizationFileEdit Edit, string Group) x) => x.Group).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			if (list3.Count > 1)
			{
				return Fail(Loc.T("error.optMod.ptfxCullOwners", ("target", item9.First().Item1.TargetPath), ("owners", "'" + string.Join("', '", list3) + "'")));
			}
		}
		List<string> list4 = byArchive.Keys.Concat(ptfxCulls.Select(((OptimizationFileEdit Edit, string Group) x) => x.Edit.Archive)).Concat(binaryRestores.Select(((string Archive, string Target, string Group) x) => x.Archive)).Concat(interiorRemovals.Select(((string Archive, string Target, string Group) x) => x.Archive))
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();
		if (list4.Count == 0)
		{
			return new Outcome(Success: true, null, changed, skipped, touched, notes);
		}
		foreach (string archive in list4)
		{
			ct.ThrowIfCancellationRequested();
			string liveArchive = Path.Combine(_gtaRoot, archive);
			string work = Path.Combine(Path.GetTempPath(), "mg-optmod-" + Guid.NewGuid().ToString("N"));
			try
			{
				PatchAssembly assembly = new PatchAssembly(Path.Combine(work, "patch"));
				if (byArchive.TryGetValue(archive, out Dictionary<string, Dictionary<string, (string Value, string Group)>> files))
				{
					List<ModTextPatchBuilder.FilePlan> plans = new List<ModTextPatchBuilder.FilePlan>();
					string key;
					foreach (KeyValuePair<string, Dictionary<string, (string, string)>> item10 in files)
					{
						item10.Deconstruct(out key, out var value3);
						string target = key;
						Dictionary<string, (string, string)> dictionary = value3;
						List<KeyValuePair<string, (string, string)>> list5 = dictionary.Where((KeyValuePair<string, (string Value, string Group)> kv) =>
						{
							switch (kv.Key)
							{
							case "@replace":
							case "@restore":
							case "@regex":
								return true;
							default:
								return false;
							}
						}).ToList();
						if (list5.Count == 0)
						{
							plans.Add(new ModTextPatchBuilder.FilePlan(target, dictionary.Select((KeyValuePair<string, (string Value, string Group)> kv) => new ModTextPatchBuilder.Edit(kv.Key, kv.Value.Value)).ToList()));
							continue;
						}
						if (dictionary.Count > list5.Count)
						{
							return Fail(Loc.T("error.optMod.groupReplacesWholeFile", ("target", target), ("v", list5[0].Value.Item2)) + Loc.T("error.optMod.otherEditsLines"));
						}
						if (list5.Count > 1)
						{
							return Fail(Loc.T("error.optMod.twoWholeFileReplacements", ("target", target)));
						}
						if (list5[0].Key == "@regex")
						{
							(string, string)? regex = OptimizationFileEdit.ParseRegexSpec(list5[0].Value.Item1);
							if (!regex.HasValue)
							{
								return Fail(Loc.T("error.optMod.badRegexSpec", ("target", target)));
							}
							plans.Add(new ModTextPatchBuilder.FilePlan(target, Array.Empty<ModTextPatchBuilder.Edit>(), null, regex));
							continue;
						}
						string text3;
						if (list5[0].Key == "@replace")
						{
							text3 = list5[0].Value.Item1;
						}
						else
						{
							string text4 = await BaselineTextAsync(archive, target, cleanSourceFor, ct).ConfigureAwait(continueOnCapturedContext: false);
							if (text4 == null)
							{
								if (cleanSourceFor == null || !cleanSourceFor.TryGetValue(archive, out string value4) || !File.Exists(value4))
								{
									return Fail(Loc.T("error.optMod.noCleanCopyToRestore", ("target", target), ("archive", archive)));
								}
								return Fail(Loc.T("error.optMod.cleanCopyLacksFile", ("target", target), ("archive", archive)));
							}
							text3 = text4;
							if (WeatherVanillaRain.IsWeatherXml(target) && cleanSourceFor != null && cleanSourceFor.TryGetValue(archive, out string value5) && File.Exists(value5))
							{
								text3 = WeatherVanillaRain.Apply(text3, _cleanText(value5, target));
							}
						}
						plans.Add(new ModTextPatchBuilder.FilePlan(target, Array.Empty<ModTextPatchBuilder.Edit>(), text3));
					}
					ModTextPatchBuilder.Result result = new ModTextPatchBuilder(_gtaRoot).Build(archive, plans, Path.Combine(work, "text"));
					changed.AddRange(result.Changed);
					skipped.AddRange(result.Skipped);
					if (!result.Success)
					{
						return Fail(result.ErrorMessage ?? Loc.T("error.optMod.patchBuildFailed"));
					}
					if (result.PatchDirectory != null)
					{
						assembly.Absorb(result.PatchDirectory);
					}
					foreach (ModTextPatchBuilder.Skip item11 in result.Skips ?? Array.Empty<ModTextPatchBuilder.Skip>())
					{
						if (files.TryGetValue(item11.TargetPath, out Dictionary<string, (string, string)> value6) && value6.Count != 0 && (item11.Reason != ModTextPatchBuilder.SkipReason.NoEntry || !value6.ContainsKey("@restore")))
						{
							key = ((item11.Key != null && value6.TryGetValue(item11.Key, out var value7)) ? value7.Item2 : value6.Values.First().Item2);
							ModTextPatchBuilder.SkipReason reason = item11.Reason;
							AddNote(key, reason switch
							{
								ModTextPatchBuilder.SkipReason.NoEntry => NoteKind.FileMissing, 
								ModTextPatchBuilder.SkipReason.Unreadable => NoteKind.Unreadable, 
								_ => NoteKind.KeysMissing, 
							}, item11.TargetPath);
						}
					}
				}
				List<(string TargetPath, string Value)> culls = (from x in ptfxCulls
					where string.Equals(x.Edit.Archive, archive, StringComparison.OrdinalIgnoreCase)
					select (TargetPath: x.Edit.TargetPath, Value: x.Edit.Value)).ToList();
				PtfxEffectCuller.Seed seeded = null;
				if (culls.Count > 0)
				{
					if (!File.Exists(liveArchive))
					{
						return Fail(Loc.T("error.optMod.injectFailed", ("archive", archive)));
					}
					PtfxEffectCuller.BuildResult built = await Task.Run(() => PtfxEffectCuller.BuildFiles(liveArchive, culls, Path.Combine(work, "ptfx"), () => PtfxEffectCuller.BaseCore(_gtaRoot)), ct).ConfigureAwait(continueOnCapturedContext: false);
					changed.AddRange(built.Changed);
					skipped.AddRange(built.Skipped);
					if (!built.Ok)
					{
						return Fail(built.Error ?? Loc.T("error.optMod.ptfxCullNone"));
					}
					List<string> noEntry = built.NoEntry.ToList();
					PtfxEffectCuller.Seed seeded2 = built.Seeded;
					if ((object)seeded2 != null)
					{
						if (seeded2.ContentXml != null && assembly.Has("content.xml"))
						{
							skipped.Add(seeded2.TargetPath + ": content.xml правится в этом же применении - ptfx.rpf не создаю");
							noEntry = (from c in culls
								select c.TargetPath into t
								where PtfxEffectCuller.CoreYptTargets.Contains(t, StringComparer.OrdinalIgnoreCase)
								select t).ToList();
						}
						else
						{
							seeded = seeded2;
							if (seeded2.ContentXml != null)
							{
								assembly.AddBytes("content.xml", seeded2.ContentXml);
							}
						}
					}
					foreach (var (target2, bytes, flag) in built.Files)
					{
						if (!flag || (object)seeded != null)
						{
							assembly.AddBytes(target2, bytes, (!flag) ? ActionType.Replace : ActionType.Import);
						}
					}
					foreach (IGrouping<string, (OptimizationFileEdit, string)> item12 in ptfxCulls.Where(((OptimizationFileEdit Edit, string Group) x) => string.Equals(x.Edit.Archive, archive, StringComparison.OrdinalIgnoreCase)).GroupBy(((OptimizationFileEdit Edit, string Group) x) => x.Group, StringComparer.OrdinalIgnoreCase))
					{
						foreach (var item13 in item12.Where(((OptimizationFileEdit Edit, string Group) x) => built.Broken.Contains(x.Edit.TargetPath, StringComparer.OrdinalIgnoreCase)))
						{
							OptimizationFileEdit item3 = item13.Item1;
							AddNote(item12.Key, NoteKind.ParticlesUnreadable, item3.TargetPath);
						}
						List<(OptimizationFileEdit, string)> list6 = item12.Where(((OptimizationFileEdit Edit, string Group) x) => noEntry.Contains(x.Edit.TargetPath, StringComparer.OrdinalIgnoreCase)).ToList();
						if (list6.Count == 0)
						{
							continue;
						}
						NoteKind kind = (item12.Any(((OptimizationFileEdit Edit, string Group) x) => !noEntry.Contains(x.Edit.TargetPath, StringComparer.OrdinalIgnoreCase) && !built.Broken.Contains(x.Edit.TargetPath, StringComparer.OrdinalIgnoreCase)) ? NoteKind.ParticlesPartlyMissing : NoteKind.ParticlesMissing);
						foreach (var item14 in list6)
						{
							OptimizationFileEdit item4 = item14.Item1;
							AddNote(item12.Key, kind, item4.TargetPath);
						}
					}
				}
				List<PtfxSeedJournal.Entry> unseeded = new List<PtfxSeedJournal.Entry>();
				foreach (var (text5, target, groupKey) in binaryRestores)
				{
					if (!string.Equals(text5, archive, StringComparison.OrdinalIgnoreCase) || assembly.Has(target))
					{
						continue;
					}
					byte[] live = null;
					bool flag2 = false;
					if (File.Exists(liveArchive))
					{
						try
						{
							live = PatchCustomizationSupport.ReadLiveFileBytes(liveArchive, target);
							flag2 = true;
						}
						catch
						{
						}
					}
					PtfxSeedJournal.Entry entry = null;
					try
					{
						entry = _seedJournal.Find(liveArchive, target);
					}
					catch
					{
					}
					if (flag2 && live == null)
					{
						if ((object)entry != null)
						{
							unseeded.Add(entry);
						}
						skipped.Add(target + ": записи нет в архиве - возвращать нечего");
						continue;
					}
					if (live != null && (object)entry != null && string.Equals(Convert.ToHexString(SHA256.HashData(live)), entry.Sha256, StringComparison.OrdinalIgnoreCase))
					{
						string text6 = PtfxEffectCuller.ArchiveOf(target);
						if (entry.ContentXmlAdded && !assembly.Has("content.xml"))
						{
							string text7 = UpdateRpfDeclarationCheck.ReadContentXml(liveArchive);
							string text8 = ((text7 == null) ? null : PtfxEffectCuller.WithoutPtfxDeclared(text7));
							if (text8 != null && !string.Equals(text8, text7, StringComparison.Ordinal))
							{
								assembly.AddBytes("content.xml", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text8));
							}
						}
						assembly.AddDelete(text6);
						unseeded.Add(entry);
						changed.Add(text6 + ": убран ptfx.rpf, который создавал «Выкл»");
						continue;
					}
					List<string> names = (restoreNames.TryGetValue(text5 + "|" + target, out HashSet<string> value8) ? value8.ToList() : new List<string>());
					string rwork = Path.Combine(work, "restore", target.Replace('/', '_'));
					int culled = -1;
					if (live != null && names.Count > 0)
					{
						try
						{
							culled = PtfxEffectCuller.CountCulled(live, names, rwork);
						}
						catch
						{
							culled = -1;
						}
						if (culled == 0)
						{
							skipped.Add(target + ": эффекты не погашены - возвращать нечего");
							continue;
						}
					}
					byte[] array = null;
					if ((object)entry != null)
					{
						try
						{
							array = PtfxEffectCuller.BaseCore(_gtaRoot)?.Bytes;
						}
						catch
						{
						}
					}
					if (array == null)
					{
						array = await BaselineBytesAsync(archive, target, cleanSourceFor, ct).ConfigureAwait(continueOnCapturedContext: false);
					}
					if (array == null)
					{
						skipped.Add(target + ": эталона для возврата нет (группа '" + groupKey + "')");
						AddNote(groupKey, NoteKind.NoBaseline, target);
						continue;
					}
					if (live != null && culled > 0)
					{
						try
						{
							List<byte[]> list7 = new List<byte[]> { array };
							byte[] bytes2 = PtfxEffectCuller.Restore(live, list7, names, rwork, out int restored, out List<string> unrestorable);
							if (unrestorable.Count > 0 && cleanSourceFor != null && cleanSourceFor.TryGetValue(archive, out string value9) && File.Exists(value9))
							{
								byte[] array2 = PatchCustomizationSupport.TryExtractLiveFileBytes(value9, target);
								if (array2 != null && array2.Length > 0 && !array2.AsSpan().SequenceEqual(array))
								{
									list7.Add(array2);
									bytes2 = PtfxEffectCuller.Restore(live, list7, names, rwork, out restored, out unrestorable);
								}
							}
							if (unrestorable.Count == 0)
							{
								assembly.AddBytes(target, bytes2);
								changed.Add($"{target}: эффекты возвращены на месте ({restored})");
								continue;
							}
							skipped.Add(target + ": на месте не вернуть (" + string.Join("; ", unrestorable) + ") - core.ypt из эталона целиком");
						}
						catch (Exception ex)
						{
							skipped.Add(target + ": на месте не вернуть (" + ex.Message + ") - core.ypt из эталона целиком");
						}
					}
					if (live != null && live.AsSpan().SequenceEqual(array))
					{
						skipped.Add(target + ": уже как в эталоне");
						continue;
					}
					assembly.AddBytes(target, array);
					changed.Add(target + ": возвращён из эталона");
				}
				foreach (var (a, text9, _) in interiorRemovals)
				{
					if (string.Equals(a, archive, StringComparison.OrdinalIgnoreCase) && !assembly.Has(text9) && (File.Exists(liveArchive) ? PatchCustomizationSupport.TryExtractLiveFileBytes(liveArchive, text9) : null) != null)
					{
						assembly.AddDelete(text9);
						changed.Add(text9 + ": перекрытие интерьера убрано");
					}
				}
				if (assembly.Count == 0)
				{
					ForgetSeeds(unseeded);
					continue;
				}
				string patchDir = assembly.Write();
				IRpfPatchInjector injector = _injectorFactory(_gtaRoot);
				if (!(await Task.Run(() => injector.InjectPatch(patchDir), ct).ConfigureAwait(continueOnCapturedContext: false)))
				{
					return Fail(injector.LastError ?? Loc.T("error.optMod.injectFailed", ("archive", archive)));
				}
				touched++;
				if ((object)seeded != null)
				{
					try
					{
						_seedJournal.Put(new PtfxSeedJournal.Entry(liveArchive, seeded.TargetPath, seeded.Sha256, seeded.ContentXml != null, seeded.BaseArchive, DateTime.UtcNow));
					}
					catch (Exception ex2)
					{
						skipped.Add(seeded.TargetPath + ": журнал созданного ptfx.rpf не записан (" + ex2.Message + ")");
					}
				}
				ForgetSeeds(unseeded);
				files = null;
			}
			finally
			{
				try
				{
					if (Directory.Exists(work))
					{
						Directory.Delete(work, recursive: true);
					}
				}
				catch
				{
				}
			}
		}
		return new Outcome(Success: true, null, changed, skipped, touched, notes);
		string? AddEdit(OptimizationFileEdit e, string text10)
		{
			Dictionary<string, Dictionary<string, (string, string)>> dictionary4;
			if (!byArchive.TryGetValue(e.Archive, out Dictionary<string, Dictionary<string, (string, string)>> value10))
			{
				Dictionary<string, Dictionary<string, (string, string)>> dictionary2 = (byArchive[e.Archive] = new Dictionary<string, Dictionary<string, (string, string)>>(StringComparer.OrdinalIgnoreCase));
				dictionary4 = dictionary2;
			}
			else
			{
				dictionary4 = value10;
			}
			Dictionary<string, Dictionary<string, (string, string)>> dictionary5 = dictionary4;
			Dictionary<string, (string, string)> dictionary8;
			if (!dictionary5.TryGetValue(e.TargetPath, out var value11))
			{
				Dictionary<string, (string, string)> dictionary6 = (dictionary5[e.TargetPath] = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase));
				dictionary8 = dictionary6;
			}
			else
			{
				dictionary8 = value11;
			}
			Dictionary<string, (string, string)> dictionary9 = dictionary8;
			if (dictionary9.TryGetValue(e.Key, out var value12) && !string.Equals(value12.Item2, text10, StringComparison.OrdinalIgnoreCase))
			{
				return Loc.T("error.optMod.keyConflict", ("first", value12.Item2), ("second", text10), ("key", e.TargetPath + ":" + e.Key));
			}
			dictionary9[e.Key] = (e.Value, text10);
			return null;
		}
		void AddNote(string text10, NoteKind noteKind, string text11)
		{
			int num = notes.FindIndex((Note n) => n.Kind == noteKind && string.Equals(n.GroupKey, text10, StringComparison.OrdinalIgnoreCase) && string.Equals(n.TargetPath, text11, StringComparison.OrdinalIgnoreCase));
			if (num >= 0)
			{
				notes[num] = notes[num] with
				{
					Count = notes[num].Count + 1
				};
			}
			else
			{
				notes.Add(new Note(text10, noteKind, text11));
			}
		}
		Outcome Fail(string errorMessage)
		{
			return new Outcome(Success: false, errorMessage, changed, skipped, 0);
		}
		void ForgetSeeds(List<PtfxSeedJournal.Entry> entries)
		{
			foreach (PtfxSeedJournal.Entry entry2 in entries)
			{
				try
				{
					_seedJournal.Remove(entry2.UpdateRpf, entry2.TargetPath);
				}
				catch
				{
				}
			}
		}
		List<string> OverlayCores(string text10)
		{
			if (overlayCores.TryGetValue(text10, out List<string> value10))
			{
				return value10;
			}
			string text11 = Path.Combine(_gtaRoot, text10);
			try
			{
				value10 = ((text10.EndsWith("update.rpf", StringComparison.OrdinalIgnoreCase) && File.Exists(text11)) ? PtfxEffectCuller.OverlayCoreTargets(text11) : new List<string>());
			}
			catch
			{
				value10 = new List<string>();
			}
			return overlayCores[text10] = value10;
		}
		void PlanBinaryReverts(OptimizationGroup group, OptimizationOption? chosen)
		{
			foreach (OptimizationFileEdit item15 in from x in @group.Options.SelectMany((OptimizationOption o) => o.FileEdits)
				where x.IsPtfxCull
				select x)
			{
				string key2 = item15.Archive + "|" + item15.TargetPath;
				if (!restoreNames.TryGetValue(key2, out HashSet<string> value10))
				{
					value10 = (restoreNames[key2] = new HashSet<string>(StringComparer.OrdinalIgnoreCase));
				}
				value10.UnionWith(PtfxEffectCuller.ParseNames(item15.Value));
			}
			HashSet<string> hashSet3 = new HashSet<string>(chosen?.FileEdits.Where((OptimizationFileEdit x) => x.IsPtfxCull).Select((OptimizationFileEdit x) => x.Archive + "|" + x.TargetPath) ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
			HashSet<string> hashSet4 = new HashSet<string>(chosen?.FileEdits.Where((OptimizationFileEdit x) => x.IsInterior).Select((OptimizationFileEdit x) => x.Archive + "|" + x.TargetPath) ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
			foreach (OptimizationFileEdit item16 in group.Options.SelectMany((OptimizationOption o) => o.FileEdits))
			{
				string addr = item16.Archive + "|" + item16.TargetPath;
				if (item16.IsPtfxCull && !hashSet3.Contains(addr) && !binaryRestores.Any(((string Archive, string Target, string Group) x) => string.Equals(x.Archive + "|" + x.Target, addr, StringComparison.OrdinalIgnoreCase)))
				{
					binaryRestores.Add((item16.Archive, item16.TargetPath, group.Key));
				}
				if (item16.IsInterior && !hashSet4.Contains(addr) && !interiorRemovals.Any(((string Archive, string Target, string Group) x) => string.Equals(x.Archive + "|" + x.Target, addr, StringComparison.OrdinalIgnoreCase)))
				{
					interiorRemovals.Add((item16.Archive, "x64/data/cdimages/moviesubs.rpf/" + item16.TargetPath, group.Key));
				}
			}
		}
		static bool SameTarget(string a2, string t1, string b, string t2)
		{
			if (string.Equals(a2, b, StringComparison.OrdinalIgnoreCase))
			{
				return string.Equals(t1, t2, StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
	}

	internal List<(OptimizationFileEdit Edit, string GroupKey)>? ResolveResets(IReadOnlyList<OptimizationGroup> groups, IReadOnlyDictionary<string, string>? cleanSourceFor, out string? error)
	{
		(List<(OptimizationFileEdit Edit, string GroupKey)>? Result, string? Error) result = ResolveResetsAsync(groups, cleanSourceFor, CancellationToken.None).GetAwaiter().GetResult();
		List<(OptimizationFileEdit, string)> item = result.Result;
		string item2 = result.Error;
		error = item2;
		return item;
	}

	private async Task<(List<(OptimizationFileEdit Edit, string GroupKey)>? Result, string? Error)> ResolveResetsAsync(IReadOnlyList<OptimizationGroup> groups, IReadOnlyDictionary<string, string>? cleanSourceFor, CancellationToken ct)
	{
		List<(OptimizationFileEdit, string)> result = new List<(OptimizationFileEdit, string)>();
		Dictionary<string, IReadOnlyDictionary<string, string>> cache = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
		IEnumerable<IGrouping<string, (string, OptimizationFileEdit)>> enumerable = groups.SelectMany((OptimizationGroup g) => from e in g.Options.SelectMany((OptimizationOption o) => o.FileEdits)
			select (Group: g.Key, Edit: e)).GroupBy(((string Group, OptimizationFileEdit Edit) x) => x.Edit.Archive, StringComparer.OrdinalIgnoreCase);
		foreach (IGrouping<string, (string, OptimizationFileEdit)> arc in enumerable)
		{
			if (cleanSourceFor == null || !cleanSourceFor.TryGetValue(arc.Key, out string value) || !File.Exists(value))
			{
				return (Result: null, Error: Loc.T("error.optMod.resetNoCleanCopy", ("key", arc.Key)) + Loc.T("error.optMod.nothingToRestoreFrom"));
			}
			foreach (string target in arc.Where(((string Group, OptimizationFileEdit Edit) x) => !x.Edit.IsPtfxCull && !x.Edit.IsInterior && !x.Edit.IsWholeFile).Select(((string Group, OptimizationFileEdit Edit) x) => x.Edit.TargetPath).Distinct(StringComparer.OrdinalIgnoreCase))
			{
				string addr = arc.Key + "|" + target;
				if (cache.ContainsKey(addr))
				{
					continue;
				}
				try
				{
					string text = await BaselineTextAsync(arc.Key, target, cleanSourceFor, ct).ConfigureAwait(continueOnCapturedContext: false);
					Dictionary<string, string> dictionary = ((text == null) ? null : ModTextPatchBuilder.ParseKeyValues(text));
					if (dictionary == null)
					{
						return (Result: null, Error: Loc.T("error.optMod.cleanCopyLacksTarget", ("key", arc.Key), ("target", target)));
					}
					cache[addr] = dictionary;
				}
				catch (OperationCanceledException)
				{
					throw;
				}
				catch (Exception ex2)
				{
					return (Result: null, Error: Loc.T("error.optMod.cleanCopyUnreadable", ("key", arc.Key), ("v", ex2.GetType().Name), ("message", ex2.Message)));
				}
			}
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var (text2, optimizationFileEdit) in arc)
			{
				if (!hashSet.Add(text2 + "|" + optimizationFileEdit.TargetPath + "|" + (optimizationFileEdit.IsWholeFile ? "@whole" : optimizationFileEdit.Key)) || optimizationFileEdit.IsPtfxCull || optimizationFileEdit.IsInterior)
				{
					continue;
				}
				if (optimizationFileEdit.IsWholeFile)
				{
					result.Add((optimizationFileEdit with
					{
						Key = "@restore",
						Value = ""
					}, text2));
					continue;
				}
				if (!cache[optimizationFileEdit.Archive + "|" + optimizationFileEdit.TargetPath].TryGetValue(optimizationFileEdit.Key, out string value2))
				{
					return (Result: null, Error: Loc.T("error.optMod.cleanCopyLacksKey", ("targetPath", optimizationFileEdit.TargetPath), ("key", optimizationFileEdit.Key)));
				}
				result.Add((new OptimizationFileEdit(optimizationFileEdit.Archive, optimizationFileEdit.TargetPath, optimizationFileEdit.Key, value2), text2));
			}
		}
		return (Result: result, Error: null);
	}
}
