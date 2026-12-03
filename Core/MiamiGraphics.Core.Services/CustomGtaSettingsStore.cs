using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public sealed class CustomGtaSettingsStore
{
	public sealed class Item
	{
		public string Id { get; set; } = "";

		public string Name { get; set; } = "";

		public DateTime CreatedAt { get; set; }

		public DateTime UpdatedAt { get; set; }

		public GtaSettingsModel Model { get; set; } = GtaSettingsModel.Defaults();

		public bool ScreenChosen { get; set; }
	}

	private sealed class FileShape
	{
		public List<Item> Items { get; set; } = new List<Item>();
	}

	public const string MarkIdPrefix = "my-";

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	private readonly string _path;

	private readonly object _gate = new object();

	public CustomGtaSettingsStore(string? path = null)
	{
		_path = path ?? Path.Combine(AppDataRoot.DefaultBase, "config", "custom_gta_settings.json");
	}

	public static string MarkId(string id)
	{
		return "my-" + id;
	}

	public IReadOnlyList<Item> List()
	{
		lock (_gate)
		{
			return (from i in Load()
				orderby i.UpdatedAt descending
				select i).ToList();
		}
	}

	public Item? Get(string id)
	{
		lock (_gate)
		{
			return Load().FirstOrDefault((Item i) => i.Id == id);
		}
	}

	public Item Save(string? id, string name, GtaSettingsModel model, bool? screenChosen = null)
	{
		name = (name ?? "").Trim();
		if (name.Length == 0)
		{
			throw new ArgumentException("name is empty", "name");
		}
		if (name.Length > 80)
		{
			name = name.Substring(0, 80);
		}
		lock (_gate)
		{
			List<Item> list = Load();
			DateTime now = DateTime.Now;
			Item item;
			if (id == null)
			{
				item = new Item
				{
					Id = Guid.NewGuid().ToString("N"),
					CreatedAt = now
				};
				list.Add(item);
			}
			else
			{
				item = list.FirstOrDefault((Item i) => i.Id == id) ?? throw NotFound();
			}
			item.Name = name;
			item.Model = model;
			if (screenChosen.HasValue)
			{
				bool valueOrDefault = screenChosen == true;
				item.ScreenChosen = valueOrDefault;
			}
			item.UpdatedAt = now;
			Persist(list);
			return item;
		}
	}

	public Item Duplicate(string id, string copyName)
	{
		lock (_gate)
		{
			Item item = Load().FirstOrDefault((Item i) => i.Id == id) ?? throw NotFound();
			GtaSettingsModel model = JsonSerializer.Deserialize<GtaSettingsModel>(JsonSerializer.Serialize(item.Model)) ?? GtaSettingsModel.Defaults();
			return Save(null, copyName, model, item.ScreenChosen);
		}
	}

	public void Delete(string id)
	{
		lock (_gate)
		{
			List<Item> list = Load();
			if (list.RemoveAll((Item i) => i.Id == id) == 0)
			{
				throw NotFound();
			}
			Persist(list);
		}
	}

	private static InvalidOperationException NotFound()
	{
		return new InvalidOperationException(Loc.T("error.customGtaSettingNotFound"));
	}

	private List<Item> Load()
	{
		if (!File.Exists(_path))
		{
			return new List<Item>();
		}
		try
		{
			return JsonSerializer.Deserialize<FileShape>(File.ReadAllText(_path), Json)?.Items?.Where((Item i) => !string.IsNullOrEmpty(i.Id)).ToList() ?? new List<Item>();
		}
		catch (Exception ex)
		{
			FeatureLog.Write("настройки", "список «Мои сеттинги» не прочитан (" + ex.GetType().Name + "): файл отложен как .bad");
			try
			{
				File.Move(_path, _path + ".bad", overwrite: true);
			}
			catch
			{
			}
			return new List<Item>();
		}
	}

	private void Persist(List<Item> items)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(_path));
		string text = _path + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(new FileShape
		{
			Items = items
		}, Json));
		File.Move(text, _path, overwrite: true);
	}
}
