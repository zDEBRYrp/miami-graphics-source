using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxCloneBudget
{
	private sealed class Ledger
	{
		public readonly Dictionary<string, int> ByOwner = new Dictionary<string, int>(StringComparer.Ordinal);
	}

	private sealed class Scope : IDisposable
	{
		private readonly Ledger? _prev;

		private bool _done;

		public Scope(Ledger? prev)
		{
			_prev = prev;
		}

		public void Dispose()
		{
			if (!_done)
			{
				_done = true;
				Current.Value = _prev;
			}
		}
	}

	public const string Tracer = "tracer";

	public const string Hit = "hit";

	public const string Fire = "fire";

	public const string Muzzle = "muzzle";

	public static readonly IReadOnlyList<string> Owners = new string[4] { "tracer", "hit", "fire", "muzzle" };

	public const int DictionaryCeiling = 65535;

	public const int EventsPerRule = 7;

	public const int VanillaEmitters = 1993;

	public const int PracticalLimit = 0;

	private static readonly AsyncLocal<Ledger?> Current = new AsyncLocal<Ledger>();

	public static int Limit => 9077;

	public static IReadOnlyDictionary<string, int> Reserved
	{
		get
		{
			Ledger value = Current.Value;
			if (value == null)
			{
				return new Dictionary<string, int>();
			}
			return new Dictionary<string, int>(value.ByOwner, StringComparer.Ordinal);
		}
	}

	public static IDisposable Begin(IReadOnlyDictionary<string, int>? seed = null)
	{
		Ledger value = Current.Value;
		Ledger ledger = new Ledger();
		if (seed != null)
		{
			foreach (var (key, num2) in seed)
			{
				if (num2 > 0)
				{
					ledger.ByOwner[key] = num2;
				}
			}
		}
		Current.Value = ledger;
		return new Scope(value);
	}

	public static int Used()
	{
		return Current.Value?.ByOwner.Values.Sum() ?? 0;
	}

	internal static int Used(FxPrepared p)
	{
		return Counts(p).Values.Sum();
	}

	public static int Used(FxHitTunePlan plan)
	{
		return plan.Clones.Count;
	}

	internal static Dictionary<string, int> Counts(FxPrepared p)
	{
		Dictionary<string, int> res = new Dictionary<string, int>(StringComparer.Ordinal);
		Put("tracer", p.Slots.Count);
		Put("fire", p.FireOrders.Count);
		Put("hit", p.HitClonesPlanned);
		foreach (var (owner, n) in p.CloneCountsExtra)
		{
			Put(owner, n);
		}
		return res;
		void Put(string key, int num2)
		{
			if (num2 > 0)
			{
				res[key] = num2;
			}
		}
	}

	public static bool TryReserve(string owner, int count, out string reason)
	{
		reason = "";
		if (string.IsNullOrEmpty(owner))
		{
			throw new ArgumentException("owner");
		}
		if (count < 0)
		{
			count = 0;
		}
		Ledger value = Current.Value;
		Dictionary<string, int> dictionary = ((value == null) ? new Dictionary<string, int>() : value.ByOwner.Where((KeyValuePair<string, int> kv) => kv.Key != owner).ToDictionary((KeyValuePair<string, int> kv) => kv.Key, (KeyValuePair<string, int> kv) => kv.Value));
		int num = dictionary.Values.Sum() + count;
		if (num > Limit)
		{
			Dictionary<string, int> parts = new Dictionary<string, int>(dictionary) { [owner] = count };
			reason = Refusal(parts, num);
			return false;
		}
		if (value != null)
		{
			if (count == 0)
			{
				value.ByOwner.Remove(owner);
			}
			else
			{
				value.ByOwner[owner] = count;
			}
		}
		return true;
	}

	public static void Reserve(string owner, int count)
	{
		if (!TryReserve(owner, count, out string reason))
		{
			throw new FxException("cloneBudget", ("message", reason));
		}
	}

	internal static string Refusal(IReadOnlyDictionary<string, int> parts, int total)
	{
		string item = string.Join(", ", from o in Owners.Concat(parts.Keys.Where((string k) => !Owners.Contains(k)))
			where parts.TryGetValue(o, out var value) && value > 0
			select Loc.T("fxWorkshop.budget.owner." + o) + " " + parts[o]);
		return Loc.T("fxWorkshop.budget.over", ("total", total), ("limit", Limit), ("parts", item));
	}
}
