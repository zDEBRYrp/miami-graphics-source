using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public sealed class OptimizationApplyService
{
	public sealed record Selection(string GroupKey, int? OptionIdx);

	public sealed record KeyChange(string Key, string? From, string To, string GroupKey);

	public sealed record Outcome(bool Success, string? ErrorMessage, IReadOnlyList<KeyChange> Changes, IReadOnlyList<string> Warnings, string TargetPath, string? BackupPath, bool GameWasRunning, bool BaselineCaptured);

	private readonly OptimizationBaseline _baseline;

	private readonly GtaSettingsApplier _applier;

	public OptimizationApplyService(OptimizationBaseline? baseline = null, GtaSettingsApplier? applier = null)
	{
		_baseline = baseline ?? new OptimizationBaseline();
		_applier = applier ?? new GtaSettingsApplier();
	}

	public async Task<Outcome> ApplyAsync(IReadOnlyList<Selection> selections, OptimizationCatalog catalog, string gameGeneration, string? userTier, CancellationToken ct = default(CancellationToken))
	{
		string settingsPath = GtaSettingsApplier.GetSettingsPath();
		List<string> warnings = new List<string>();
		bool flag = File.Exists(settingsPath);
		string text;
		try
		{
			text = (flag ? File.ReadAllText(settingsPath) : GtaSettingsModel.Defaults().ToXml());
		}
		catch (Exception ex)
		{
			FeatureLog.Write("настройки", $"НЕ прочитан {settingsPath}: {ex.GetType().Name}: {ex.Message}");
			return Fail(settingsPath, Loc.T("error.opt.settingsXmlReadFailed", ("message", ex.Message)));
		}
		if (!flag)
		{
			warnings.Add("settings.xml не найден - применяем поверх ванильных значений, игра создаст файл сама");
		}
		GtaSettingsModel gtaSettingsModel = GtaSettingsModel.FromXml(text);
		bool captured;
		try
		{
			captured = _baseline.EnsureCaptured(gtaSettingsModel, settingsPath);
		}
		catch (Exception ex2)
		{
			captured = false;
			FeatureLog.Write("настройки", "снимок «до нас» не сохранён: " + ex2.GetType().Name + ": " + ex2.Message);
			warnings.Add("снимок исходных настроек не сохранён: " + ex2.Message);
		}
		IReadOnlyList<string> readOnlyList = catalog.Validate();
		if (readOnlyList.Count > 0)
		{
			return Fail(settingsPath, Loc.T("error.opt.catalogInconsistentPrefix") + string.Join("; ", readOnlyList.Take(3)));
		}
		Dictionary<string, (string, string)> dictionary = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
		string key2;
		foreach (Selection selection in selections)
		{
			ct.ThrowIfCancellationRequested();
			OptimizationGroup optimizationGroup = catalog.Find(selection.GroupKey);
			if ((object)optimizationGroup == null)
			{
				return Fail(settingsPath, Loc.T("error.opt.groupNotInCatalog", ("groupKey", selection.GroupKey)));
			}
			if (!optimizationGroup.Enabled)
			{
				warnings.Add("группа '" + optimizationGroup.Key + "' отключена - пропускаем");
			}
			else
			{
				if (!optimizationGroup.TouchesSettings)
				{
					continue;
				}
				if (!optimizationGroup.SupportsGeneration(gameGeneration))
				{
					return Fail(settingsPath, Loc.T("error.opt.groupUnsupportedGeneration", ("key", optimizationGroup.Key), ("gameGeneration", gameGeneration)));
				}
				if (!optimizationGroup.AvailableForTier(userTier))
				{
					return Fail(settingsPath, Loc.T("error.opt.groupNeedsSubscription", ("key", optimizationGroup.Key)));
				}
				int? optionIdx = selection.OptionIdx;
				object obj;
				if (optionIdx.HasValue)
				{
					int valueOrDefault = optionIdx.GetValueOrDefault();
					obj = ResolveOption(optimizationGroup, valueOrDefault, settingsPath, out string error) ?? throw new InvalidOperationException(error);
				}
				else
				{
					obj = ResolveReset(optimizationGroup, catalog);
				}
				foreach (KeyValuePair<string, string> item4 in (IEnumerable<KeyValuePair<string, string>>)obj)
				{
					item4.Deconstruct(out var key, out key2);
					string text2 = key;
					string item = key2;
					if (dictionary.TryGetValue(text2, out var value) && !string.Equals(value.Item2, optimizationGroup.Key, StringComparison.OrdinalIgnoreCase))
					{
						return Fail(settingsPath, Loc.T("error.opt.groupsWriteSameKey", ("groupKey", value.Item2), ("key", optimizationGroup.Key), ("key2", text2)));
					}
					dictionary[text2] = (item, optimizationGroup.Key);
				}
			}
		}
		if (dictionary.Count == 0)
		{
			return new Outcome(Success: true, null, Array.Empty<KeyChange>(), warnings, settingsPath, null, GameWasRunning: false, captured);
		}
		List<KeyChange> changes = new List<KeyChange>();
		foreach (KeyValuePair<string, (string, string)> item5 in dictionary.OrderBy((KeyValuePair<string, (string Value, string GroupKey)> p) => p.Key, StringComparer.OrdinalIgnoreCase))
		{
			item5.Deconstruct(out key2, out var value2);
			(string, string) tuple = value2;
			string key3 = key2;
			string item2 = tuple.Item1;
			string item3 = tuple.Item2;
			string text3 = GtaSettingsKeyMap.Read(gtaSettingsModel, key3);
			if (!GtaSettingsKeyMap.TryWrite(gtaSettingsModel, key3, item2, out string error2))
			{
				return Fail(settingsPath, Loc.T("error.opt.groupError", ("groupKey", item3), ("err", error2)));
			}
			string text4 = GtaSettingsKeyMap.Read(gtaSettingsModel, key3) ?? item2;
			if (!string.Equals(text3, text4, StringComparison.Ordinal))
			{
				changes.Add(new KeyChange(key3, text3, text4, item3));
			}
		}
		if (changes.Count == 0)
		{
			return new Outcome(Success: true, null, changes, warnings, settingsPath, null, GameWasRunning: false, captured);
		}
		XDocument xDocument;
		try
		{
			xDocument = XDocument.Parse(text);
		}
		catch
		{
			xDocument = XDocument.Parse(gtaSettingsModel.ToXml());
		}
		gtaSettingsModel.ApplyTo(xDocument);
		GtaSettingsApplier.ApplyResult applyResult = await _applier.ApplyAsync(xDocument.ToString(), ct).ConfigureAwait(continueOnCapturedContext: false);
		bool success = applyResult.Success;
		string? errorMessage = applyResult.ErrorMessage;
		IReadOnlyList<KeyChange> changes2;
		if (!applyResult.Success)
		{
			IReadOnlyList<KeyChange> readOnlyList2 = Array.Empty<KeyChange>();
			changes2 = readOnlyList2;
		}
		else
		{
			changes2 = changes;
		}
		return new Outcome(success, errorMessage, changes2, warnings, applyResult.TargetPath, applyResult.BackupPath, applyResult.GameWasRunning, captured);
	}

	private static IReadOnlyDictionary<string, string>? ResolveOption(OptimizationGroup group, int idx, string targetPath, out string? error)
	{
		OptimizationOption optimizationOption = group.OptionAt(idx);
		if ((object)optimizationOption == null)
		{
			error = Loc.T("error.opt.groupVariantMissing", ("key", group.Key), ("idx", idx));
			return null;
		}
		error = null;
		return optimizationOption.Settings;
	}

	private IReadOnlyDictionary<string, string> ResolveReset(OptimizationGroup group, OptimizationCatalog catalog)
	{
		GtaSettingsModel model = GtaSettingsModel.Defaults();
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in catalog.KeysOwnedBy(group.Key))
		{
			string text = _baseline.ValueOf(item) ?? GtaSettingsKeyMap.Read(model, item);
			if (text != null)
			{
				dictionary[item] = text;
			}
		}
		return dictionary;
	}

	private static Outcome Fail(string targetPath, string message)
	{
		return new Outcome(Success: false, message, Array.Empty<KeyChange>(), Array.Empty<string>(), targetPath, null, GameWasRunning: false, BaselineCaptured: false);
	}
}
