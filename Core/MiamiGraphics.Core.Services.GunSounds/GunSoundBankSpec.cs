using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record GunSoundBankSpec(IReadOnlyDictionary<string, string?> CleanSfx, IReadOnlyList<(string Rel, string Inner, string File)> Awc)
{
	private static readonly ConditionalWeakTable<object, GunSoundBankSpec> Known = new ConditionalWeakTable<object, GunSoundBankSpec>();

	internal static void Remember(object banks, GunSoundBankSpec spec)
	{
		try
		{
			Known.AddOrUpdate(banks, spec);
		}
		catch
		{
		}
	}

	public static GunSoundBankSpec? Of(object? banks)
	{
		if (banks == null || !Known.TryGetValue(banks, out GunSoundBankSpec value))
		{
			return null;
		}
		return value;
	}

	public void AddArgs(Dictionary<string, object?> a)
	{
		a["clean_sfx"] = ((IEnumerable<KeyValuePair<string, string>>)CleanSfx).ToDictionary((Func<KeyValuePair<string, string>, string>)((KeyValuePair<string, string> kv) => kv.Key), (Func<KeyValuePair<string, string>, object>)((KeyValuePair<string, string> kv) => kv.Value), (IEqualityComparer<string>?)StringComparer.OrdinalIgnoreCase);
		a["awc_backups"] = ((IEnumerable<(string, string, string)>)Awc).Select((Func<(string, string, string), object>)(((string Rel, string Inner, string File) x) =>
		{
			Dictionary<string, object> dictionary = new Dictionary<string, object>();
			(dictionary["rel"], dictionary["inner"], dictionary["file"]) = x;
			return dictionary;
		})).ToArray();
	}
}
