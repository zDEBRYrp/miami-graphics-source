using System;
using System.Collections.Generic;
using System.Linq;
using MiamiGraphics.Core.InstallEngine;

namespace MiamiGraphics.Shell.Admin;

public sealed class InstalledGunpackState
{
	public int SchemaVersion { get; set; } = 1;

	public string? ActiveGunpackId { get; set; }

	public string? ActiveGunpackName { get; set; }

	public string? WeaponsRpfSha256 { get; set; }

	public DateTime? InstalledAt { get; set; }

	public string? Kind { get; set; }

	public bool IsAnimated => GunpackKinds.IsAnimated(Kind);

	public string? AnimSnapshotDir { get; set; }

	public LayerStack? Layers { get; set; }

	public IReadOnlyList<LayerRecord> Overlays
	{
		get
		{
			LayerStack layers = Layers;
			if (layers != null)
			{
				List<LayerRecord> layers2 = layers.Layers;
				if (layers2 != null && layers2.Count > 1)
				{
					return layers.Layers.Skip(1).ToList();
				}
			}
			return Array.Empty<LayerRecord>();
		}
	}

	public LayerStack LayerStackOrLegacy()
	{
		LayerStack layers = Layers;
		if (layers != null)
		{
			List<LayerRecord> layers2 = layers.Layers;
			if (layers2 != null && layers2.Count > 0)
			{
				return Layers.Clone();
			}
		}
		LayerStack layerStack = new LayerStack();
		if (!string.IsNullOrWhiteSpace(ActiveGunpackId))
		{
			layerStack.Layers.Add(new LayerRecord
			{
				ModId = ActiveGunpackId,
				Name = ActiveGunpackName,
				InstalledAt = (InstalledAt ?? DateTime.UtcNow),
				Extra = (string.IsNullOrEmpty(WeaponsRpfSha256) ? null : new Dictionary<string, string> { ["weaponsSha256"] = WeaponsRpfSha256 })
			});
		}
		return layerStack;
	}

	public bool HasPack(string? packId)
	{
		if (!string.IsNullOrWhiteSpace(packId))
		{
			if (!string.Equals(ActiveGunpackId, packId, StringComparison.OrdinalIgnoreCase))
			{
				return Layers?.Contains(packId) ?? false;
			}
			return true;
		}
		return false;
	}
}
