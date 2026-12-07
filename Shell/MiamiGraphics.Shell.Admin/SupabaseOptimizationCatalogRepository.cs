using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Shell.Services;

namespace MiamiGraphics.Shell.Admin;

public sealed class SupabaseOptimizationCatalogRepository : IOptimizationCatalogRepository
{
	private sealed class GroupRow
	{
		public string Id { get; set; } = string.Empty;

		public string Key { get; set; } = string.Empty;

		public string? Style { get; set; }

		public List<string>? Methods { get; set; }

		public int ResetIndex { get; set; }

		public List<string>? GenCompatibility { get; set; }

		public List<string>? Tiers { get; set; }

		public int Position { get; set; }

		public bool Beta { get; set; }

		public bool Enabled { get; set; } = true;

		public string? IconUrl { get; set; }

		public Dictionary<string, string>? Title { get; set; }

		public Dictionary<string, string>? Description { get; set; }
	}

	private sealed class OptionRow
	{
		public string Id { get; set; } = string.Empty;

		public string GroupId { get; set; } = string.Empty;

		public int Idx { get; set; }

		public Dictionary<string, string>? Name { get; set; }

		public Dictionary<string, string>? ProgressMessage { get; set; }

		public string? PreviewUrl { get; set; }

		public string? FpsLabel { get; set; }
	}

	private sealed class OptionSettingRow
	{
		public string OptionId { get; set; } = string.Empty;

		public string SettingKey { get; set; } = string.Empty;

		public string SettingValue { get; set; } = string.Empty;
	}

	private sealed class KeyOwnerRow
	{
		public string SettingKey { get; set; } = string.Empty;

		public string GroupId { get; set; } = string.Empty;

		public string? Note { get; set; }
	}

	private sealed class OptionFileEditRow
	{
		public string OptionId { get; set; } = string.Empty;

		public string? Archive { get; set; }

		public string TargetPath { get; set; } = string.Empty;

		public string EditKey { get; set; } = string.Empty;

		public string EditValue { get; set; } = string.Empty;
	}

	private sealed class FileKeyOwnerRow
	{
		public string TargetPath { get; set; } = string.Empty;

		public string EditKey { get; set; } = string.Empty;

		public string GroupId { get; set; } = string.Empty;

		public string? Note { get; set; }
	}

	private readonly SupabaseClient _sb;

	public SupabaseOptimizationCatalogRepository(SupabaseClient sb)
	{
		_sb = sb;
	}

	public async Task<OptimizationCatalog> GetAsync(CancellationToken ct = default(CancellationToken))
	{
		Task<List<GroupRow>> groupTask = _sb.SelectAsync<GroupRow>("optimization_groups", "select=*&enabled=eq.true&order=position.asc", ct);
		Task<List<OptionRow>> optionTask = _sb.SelectAsync<OptionRow>("optimization_options", "select=*&order=idx.asc", ct);
		Task<List<OptionSettingRow>> settingTask = _sb.SelectAsync<OptionSettingRow>("optimization_option_settings", "select=*", ct);
		Task<List<KeyOwnerRow>> ownerTask = _sb.SelectAsync<KeyOwnerRow>("optimization_key_owner", "select=*", ct);
		Task<List<OptionFileEditRow>> fileEditTask = _sb.SelectAsync<OptionFileEditRow>("optimization_option_file_edits", "select=*", ct);
		Task<List<FileKeyOwnerRow>> fileOwnerTask = _sb.SelectAsync<FileKeyOwnerRow>("optimization_file_key_owner", "select=*", ct);
		await Task.WhenAll(groupTask, optionTask, settingTask, ownerTask, fileEditTask, fileOwnerTask);
		List<GroupRow> groupRows = await groupTask;
		List<OptionRow> optionRows = await optionTask;
		List<OptionSettingRow> settingRows = await settingTask;
		List<KeyOwnerRow> ownerRows = await ownerTask;
		List<OptionFileEditRow> fileEditRows = await fileEditTask;
		List<FileKeyOwnerRow> list = await fileOwnerTask;
		Dictionary<string, IReadOnlyDictionary<string, string>> settingsByOption = (from s in settingRows
			group s by s.OptionId).ToDictionary((Func<IGrouping<string, OptionSettingRow>, string>)((IGrouping<string, OptionSettingRow> g) => g.Key), (Func<IGrouping<string, OptionSettingRow>, IReadOnlyDictionary<string, string>>)((IGrouping<string, OptionSettingRow> g) => g.GroupBy((OptionSettingRow x) => x.SettingKey, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, OptionSettingRow> x) => x.Key, (IGrouping<string, OptionSettingRow> x) => x.First().SettingValue, StringComparer.OrdinalIgnoreCase)));
		Dictionary<string, List<OptionRow>> optionsByGroup = (from o in optionRows
			group o by o.GroupId).ToDictionary((IGrouping<string, OptionRow> g) => g.Key, (IGrouping<string, OptionRow> g) => g.OrderBy((OptionRow o) => o.Idx).ToList());
		Dictionary<string, IReadOnlyList<OptimizationFileEdit>> editsByOption = (from e in fileEditRows
			group e by e.OptionId).ToDictionary((Func<IGrouping<string, OptionFileEditRow>, string>)((IGrouping<string, OptionFileEditRow> g) => g.Key), (Func<IGrouping<string, OptionFileEditRow>, IReadOnlyList<OptimizationFileEdit>>)((IGrouping<string, OptionFileEditRow> g) => g.Select((OptionFileEditRow e) => new OptimizationFileEdit(string.IsNullOrWhiteSpace(e.Archive) ? "update\\update.rpf" : e.Archive, e.TargetPath, e.EditKey, e.EditValue)).ToList()));
		Dictionary<string, string> dictionary = groupRows.ToDictionary((GroupRow g) => g.Id, (GroupRow g) => g.Key);
		List<OptimizationGroup> groups = groupRows.Select((GroupRow g) => new OptimizationGroup(g.Key, g.Style ?? "toggle", g.Methods ?? new List<string> { "setting" }, g.ResetIndex, g.GenCompatibility ?? new List<string>(), g.Tiers ?? new List<string>(), g.Position, g.Beta, g.Enabled, g.IconUrl ?? string.Empty, g.Title ?? new Dictionary<string, string>(), g.Description ?? new Dictionary<string, string>(), (optionsByGroup.TryGetValue(g.Id, out var value3) ? value3 : new List<OptionRow>()).Select((OptionRow o) =>
		{
			int idx = o.Idx;
			Dictionary<string, string>? name = o.Name ?? new Dictionary<string, string>();
			Dictionary<string, string>? progressMessage = o.ProgressMessage ?? new Dictionary<string, string>();
			string? previewUrl = o.PreviewUrl ?? string.Empty;
			string? fpsLabel = o.FpsLabel ?? string.Empty;
			IReadOnlyDictionary<string, string> settings;
			if (!settingsByOption.TryGetValue(o.Id, out var value4))
			{
				IReadOnlyDictionary<string, string> readOnlyDictionary = new Dictionary<string, string>();
				settings = readOnlyDictionary;
			}
			else
			{
				settings = value4;
			}
			IReadOnlyList<OptimizationFileEdit> fileEdits;
			if (!editsByOption.TryGetValue(o.Id, out var value5))
			{
				IReadOnlyList<OptimizationFileEdit> readOnlyList = Array.Empty<OptimizationFileEdit>();
				fileEdits = readOnlyList;
			}
			else
			{
				fileEdits = value5;
			}
			return new OptimizationOption(idx, name, progressMessage, previewUrl, fpsLabel, settings, fileEdits);
		}).ToList())).ToList();
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (KeyOwnerRow item in ownerRows)
		{
			if (dictionary.TryGetValue(item.GroupId, out var value))
			{
				dictionary2[item.SettingKey] = value;
			}
		}
		Dictionary<string, string> dictionary3 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (FileKeyOwnerRow item2 in list)
		{
			if (dictionary.TryGetValue(item2.GroupId, out var value2))
			{
				dictionary3[OptimizationCatalog.FileKey(item2.TargetPath, item2.EditKey)] = value2;
			}
		}
		return new OptimizationCatalog(groups, dictionary2, dictionary3);
	}
}
