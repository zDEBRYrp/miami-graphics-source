using System;
using System.Collections.Generic;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.HotSwap;

public sealed class HotSwapPlan
{
	public const int RockstarReturnPauseMs = 250;

	private static readonly Dictionary<HotSwapMethod, HotSwapPlan> Table = new Dictionary<HotSwapMethod, HotSwapPlan>
	{
		[HotSwapMethod.AgentSameFolder] = new HotSwapPlan(HotSwapMethod.AgentSameFolder, HotSwapTrigger.Agent, HotSwapStoreKind.GameVolumeDefault, HotSwapPrimitive.AtomicReplace, killBeforeReturn: false, 250, 3000, replaceXList: false, "Агент следит сам, копии на диске игры"),
		[HotSwapMethod.AgentOtherFolder] = new HotSwapPlan(HotSwapMethod.AgentOtherFolder, HotSwapTrigger.Agent, HotSwapStoreKind.CustomFolder, HotSwapPrimitive.AtomicReplace, killBeforeReturn: false, 250, 3000, replaceXList: false, "Агент следит сам, копии в своей папке"),
		[HotSwapMethod.ManualSameFolder] = new HotSwapPlan(HotSwapMethod.ManualSameFolder, HotSwapTrigger.Manual, HotSwapStoreKind.GameVolumeDefault, HotSwapPrimitive.AtomicReplace, killBeforeReturn: false, 1000, 0, replaceXList: false, "Ручной триггер, копии на диске игры"),
		[HotSwapMethod.ManualOtherFolder] = new HotSwapPlan(HotSwapMethod.ManualOtherFolder, HotSwapTrigger.Manual, HotSwapStoreKind.CustomFolder, HotSwapPrimitive.SafeCopy, killBeforeReturn: false, 1000, 0, replaceXList: false, "Ручной триггер, копии в своей папке (копированием)"),
		[HotSwapMethod.ReplaceXCopy] = new HotSwapPlan(HotSwapMethod.ReplaceXCopy, HotSwapTrigger.Agent, HotSwapStoreKind.GameVolumeDefault, HotSwapPrimitive.SafeCopy, killBeforeReturn: true, 500, 0, replaceXList: true, "Как ReplaceX: агент, копирование, гашение игры")
	};

	public HotSwapMethod Method { get; }

	public HotSwapTrigger Trigger { get; }

	public HotSwapStoreKind Store { get; }

	public HotSwapPrimitive Primitive { get; }

	public bool RequireSameVolume => Primitive == HotSwapPrimitive.AtomicReplace;

	public bool KillGameBeforeReturn { get; }

	public int PollMs { get; }

	public int DisarmDebounceMs { get; }

	public bool UseReplaceXProcessList { get; }

	public string Title { get; }

	public string LocalizedTitle => Loc.T($"misc.hotSwapMethod{(int)Method}Title");

	public int ReturnPauseMs(bool rockstarVersion)
	{
		int num = ((Trigger == HotSwapTrigger.Manual) ? Math.Max(DisarmDebounceMs, 3000) : DisarmDebounceMs);
		if (!rockstarVersion)
		{
			return num;
		}
		return Math.Min(num, 250);
	}

	private HotSwapPlan(HotSwapMethod method, HotSwapTrigger trigger, HotSwapStoreKind store, HotSwapPrimitive primitive, bool killBeforeReturn, int pollMs, int disarmDebounceMs, bool replaceXList, string title)
	{
		Method = method;
		Trigger = trigger;
		Store = store;
		Primitive = primitive;
		KillGameBeforeReturn = killBeforeReturn;
		PollMs = pollMs;
		DisarmDebounceMs = disarmDebounceMs;
		UseReplaceXProcessList = replaceXList;
		Title = title;
	}

	public static HotSwapPlan For(HotSwapMethod method)
	{
		return Table[Normalize((int)method)];
	}

	public static HotSwapPlan For(int method)
	{
		return Table[Normalize(method)];
	}

	public static HotSwapMethod Normalize(int method)
	{
		if (!Table.ContainsKey((HotSwapMethod)method))
		{
			return HotSwapMethod.AgentSameFolder;
		}
		return (HotSwapMethod)method;
	}

	public static bool NeedsAgent(HotSwapMethod method)
	{
		return For(method).Trigger == HotSwapTrigger.Agent;
	}

	public static bool IsManual(HotSwapMethod method)
	{
		return For(method).Trigger == HotSwapTrigger.Manual;
	}
}
