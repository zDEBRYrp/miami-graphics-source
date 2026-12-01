using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundWeaponTarget
{
	public string WeaponName { get; set; } = "";

	public string AudioItem { get; set; } = "";

	public string SettingsHash { get; set; } = "";

	public string SettingsRecordB64 { get; set; } = "";

	public GunSoundRelLocation SettingsSource { get; set; } = new GunSoundRelLocation();

	public Dictionary<string, string> Fields { get; set; } = new Dictionary<string, string>();

	public string? PlayerBank { get; set; }

	public GunSoundBankLocation? PlayerBankSource { get; set; }

	public List<string> BankDependentFields { get; set; } = new List<string>();

	public bool IsAuto { get; set; }

	public int FireRateMs { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public int HoldRateMs { get; set; }

	[JsonIgnore]
	public int ShotIntervalMs
	{
		get
		{
			if (HoldRateMs <= 0)
			{
				return FireRateMs;
			}
			return HoldRateMs;
		}
	}

	[JsonIgnore]
	public int AudioIntervalMs
	{
		get
		{
			if (IsAuto)
			{
				int? autoRetriggerMs = AutoRetriggerMs;
				if (autoRetriggerMs.HasValue && autoRetriggerMs.GetValueOrDefault() > 0)
				{
					return AutoRetriggerMs.Value;
				}
			}
			return ShotIntervalMs;
		}
	}

	public bool HasSuppressor { get; set; }

	public int? AutoRetriggerMs { get; set; }

	public List<string>? SharedSettingsWith { get; set; }

	public int? SettingsOrder { get; set; }

	public bool? OverridableByHost { get; set; }

	public GunSoundItemTarget? Item { get; set; }

	public GunSoundDefiner? SettingsDefiner { get; set; }

	public string RegistrationGroup { get; set; } = "streaming";

	public List<string>? SharedItemWith { get; set; }

	[JsonIgnore]
	public uint SettingsHashValue => ParseHash(SettingsHash);

	public uint Field(string name)
	{
		if (!Fields.TryGetValue(name, out string value))
		{
			return 0u;
		}
		return ParseHash(value);
	}

	public byte[] SettingsRecord()
	{
		return Convert.FromBase64String(SettingsRecordB64);
	}

	internal static uint ParseHash(string? s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return 0u;
		}
		s = s.Trim();
		if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			string text = s;
			s = text.Substring(2, text.Length - 2);
		}
		if (!uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
		{
			return 0u;
		}
		return result;
	}

	internal static string FormatHash(uint h)
	{
		return "0x" + h.ToString("X8", CultureInfo.InvariantCulture);
	}
}
