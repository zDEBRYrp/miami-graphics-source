using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace MiamiGraphics.Shell.Services;

public static class GunScaleSettings
{
	public sealed class Snapshot
	{
		public float PackScale { get; set; } = 1f;

		public Dictionary<string, float> PerGun { get; set; } = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

		public bool IsStandard
		{
			get
			{
				if (Math.Abs(PackScale - 1f) < 0.001f)
				{
					return PerGun.Count == 0;
				}
				return false;
			}
		}

		public Snapshot Clone()
		{
			return new Snapshot
			{
				PackScale = PackScale,
				PerGun = new Dictionary<string, float>(PerGun, StringComparer.OrdinalIgnoreCase)
			};
		}
	}

	public static readonly float[] Allowed = new float[3] { 1f, 0.75f, 0.5f };

	private static readonly object Gate = new object();

	private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		WriteIndented = true
	};

	private static string ConfigPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config", "gun_scale.json");

	public static float Normalize(float scale)
	{
		float num = Allowed[0];
		float[] allowed = Allowed;
		foreach (float num2 in allowed)
		{
			if (Math.Abs(num2 - scale) < Math.Abs(num - scale))
			{
				num = num2;
			}
		}
		return num;
	}

	public static Snapshot Get()
	{
		lock (Gate)
		{
			try
			{
				if (!File.Exists(ConfigPath))
				{
					return new Snapshot();
				}
				Snapshot snapshot = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(ConfigPath), JsonOpts) ?? new Snapshot();
				Snapshot snapshot2 = new Snapshot
				{
					PackScale = Normalize(snapshot.PackScale)
				};
				foreach (var (text2, scale) in snapshot.PerGun ?? new Dictionary<string, float>())
				{
					if (!string.IsNullOrWhiteSpace(text2))
					{
						snapshot2.PerGun[text2.Trim().ToLowerInvariant()] = Normalize(scale);
					}
				}
				return snapshot2;
			}
			catch (Exception)
			{
				return new Snapshot();
			}
		}
	}

	public static void Set(Snapshot s)
	{
		lock (Gate)
		{
			string configPath = ConfigPath;
			Directory.CreateDirectory(Path.GetDirectoryName(configPath));
			string text = configPath + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(s, JsonOpts));
			File.Move(text, configPath, overwrite: true);
		}
	}
}
