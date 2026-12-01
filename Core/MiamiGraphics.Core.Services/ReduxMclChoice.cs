namespace MiamiGraphics.Core.Services;

public static class ReduxMclChoice
{
	public enum Kind
	{
		Keep,
		Analog,
		Off
	}

	public sealed record ReapplyPlan(bool StripHatemods, bool PutAnalog, bool PutOurs);

	public static Kind Parse(bool analog, bool off)
	{
		if (!off)
		{
			if (!analog)
			{
				return Kind.Keep;
			}
			return Kind.Analog;
		}
		return Kind.Off;
	}

	public static (bool Analog, bool Off) Fields(Kind choice)
	{
		return (Analog: choice == Kind.Analog, Off: choice == Kind.Off);
	}

	public static bool EnabledAfter(Kind choice, bool enabled)
	{
		return (choice != Kind.Off) & enabled;
	}

	public static ReapplyPlan Reapply(bool reduxHatemods, bool reduxWorking, bool? analog, bool hatemodsOff, bool enabled)
	{
		if (reduxHatemods && analog == true)
		{
			return new ReapplyPlan(StripHatemods: true, PutAnalog: true, PutOurs: false);
		}
		if (reduxHatemods && !hatemodsOff)
		{
			return new ReapplyPlan(StripHatemods: false, PutAnalog: false, PutOurs: false);
		}
		return new ReapplyPlan(hatemodsOff, PutAnalog: false, enabled && !reduxWorking);
	}

	public static bool InRedux(bool reduxWorking, bool reduxHatemods, bool? analog, bool hatemodsOff)
	{
		if (!reduxWorking)
		{
			if (reduxHatemods && analog != true)
			{
				return !hatemodsOff;
			}
			return false;
		}
		return true;
	}

	public static (bool? Analog, bool Off) AfterRemove(bool? analog, bool hatemodsOff, bool reduxRemoved, bool reduxHatemods)
	{
		bool flag = reduxRemoved & reduxHatemods;
		return (Analog: (!analog.HasValue && !flag) ? ((bool?)null) : new bool?(false), Off: (hatemodsOff || analog == true) | flag);
	}

	public static bool HealEnabledFromDisk(bool? analog)
	{
		return analog != true;
	}
}
