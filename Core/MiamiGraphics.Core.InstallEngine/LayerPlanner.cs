using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.InstallEngine;

public static class LayerPlanner
{
	public static string NormalizeSlot(string slot)
	{
		return (slot ?? "").Trim().ToLowerInvariant();
	}

	private static List<string> NormalizeSlots(IEnumerable<string>? slots)
	{
		return (from s in (slots ?? Array.Empty<string>()).Select(NormalizeSlot)
			where s.Length > 0
			select s).Distinct(StringComparer.Ordinal).ToList();
	}

	public static InstallPlan Plan(LayerStack stack, string modId, IEnumerable<string> slots)
	{
		if (string.IsNullOrWhiteSpace(modId))
		{
			throw new ArgumentException("modId пуст", "modId");
		}
		List<string> list = NormalizeSlots(slots);
		HashSet<string> mineSet = new HashSet<string>(list, StringComparer.Ordinal);
		List<LayerConflict> list2 = new List<LayerConflict>();
		bool reinstall = false;
		foreach (LayerRecord layer in stack.Layers)
		{
			if (string.Equals(layer.ModId, modId, StringComparison.OrdinalIgnoreCase))
			{
				reinstall = true;
				continue;
			}
			List<string> list3 = NormalizeSlots(layer.Slots);
			List<string> list4 = list3.Where(mineSet.Contains).ToList();
			List<string> keeps = list3.Where((string s) => !mineSet.Contains(s)).ToList();
			if (list3.Count == 0 || list4.Count > 0)
			{
				list2.Add(new LayerConflict(layer.ModId, list4, keeps));
			}
		}
		return new InstallPlan(modId, list, list2, reinstall);
	}

	public static LayerStack Apply(LayerStack stack, InstallPlan plan, LayerRecord layer)
	{
		if (!string.Equals(layer.ModId, plan.ModId, StringComparison.OrdinalIgnoreCase))
		{
			throw new ArgumentException("слой не того мода, что в плане", "layer");
		}
		HashSet<string> gone = new HashSet<string>(plan.ReplacedWhole, StringComparer.OrdinalIgnoreCase) { plan.ModId };
		LayerStack layerStack = stack.Clone();
		layerStack.Layers.RemoveAll((LayerRecord l) => gone.Contains(l.ModId));
		LayerRecord layerRecord = layer.Clone();
		layerRecord.Slots = NormalizeSlots(layerRecord.Slots);
		layerStack.Layers.Add(layerRecord);
		return layerStack;
	}

	public static LayerStack Remove(LayerStack stack, string modId)
	{
		LayerStack layerStack = stack.Clone();
		layerStack.Layers.RemoveAll((LayerRecord l) => string.Equals(l.ModId, modId, StringComparison.OrdinalIgnoreCase));
		return layerStack;
	}

	public static IReadOnlyDictionary<string, string> EffectiveOwners(LayerStack stack)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (LayerRecord layer in stack.Layers)
		{
			foreach (string item in NormalizeSlots(layer.Slots))
			{
				dictionary[item] = layer.ModId;
			}
		}
		return dictionary;
	}

	public static IReadOnlyList<string> VisibleSlots(LayerStack stack, string modId)
	{
		return (from kv in EffectiveOwners(stack)
			where string.Equals(kv.Value, modId, StringComparison.OrdinalIgnoreCase)
			select kv.Key).OrderBy((string s) => s, StringComparer.Ordinal).ToList();
	}

	public static IReadOnlyDictionary<string, string?> Revealed(LayerStack stack, string modId)
	{
		IReadOnlyDictionary<string, string> readOnlyDictionary = EffectiveOwners(stack);
		IReadOnlyDictionary<string, string> readOnlyDictionary2 = EffectiveOwners(Remove(stack, modId));
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var (key, a) in readOnlyDictionary)
		{
			if (string.Equals(a, modId, StringComparison.OrdinalIgnoreCase))
			{
				dictionary[key] = (readOnlyDictionary2.TryGetValue(key, out var value) ? value : null);
			}
		}
		return dictionary;
	}
}
