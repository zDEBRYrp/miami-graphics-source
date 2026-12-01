using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.PcDiag;

public static class PcDiagRamRating
{
	public static PartRating Rate(PcSnapshot snap)
	{
		IReadOnlyList<RamStickInfo> readOnlyList = snap.RamSticks ?? Array.Empty<RamStickInfo>();
		if (readOnlyList.Count == 0)
		{
			return new PartRating(PartTier.Unknown, "");
		}
		int num = (int)Math.Round((double)snap.TotalRamBytes / 1073741824.0);
		if (num <= 0)
		{
			num = (int)Math.Round((double)readOnlyList.Sum((RamStickInfo s) => s.CapacityBytes) / 1073741824.0);
		}
		int num2 = ChannelCount(readOnlyList);
		bool flag = readOnlyList.All((RamStickInfo s) => s.RatedMt <= 0 || s.ConfiguredMt <= 0 || s.ConfiguredMt >= s.RatedMt - 132);
		string text = ((readOnlyList[0].ConfiguredMt > 0) ? Loc.T("pcdiag.ram.speedMt", ("mt", readOnlyList[0].ConfiguredMt)) : "");
		if (num < 12)
		{
			return new PartRating(PartTier.D, Loc.T("pcdiag.ram.lowCapacity", ("gb", num)));
		}
		if (num2 < 2)
		{
			return new PartRating(PartTier.C, Loc.T("pcdiag.ram.singleChannel"));
		}
		string text2 = Loc.T("pcdiag.ram.dualChannel") + ((text.Length > 0) ? (", " + text) : "");
		if (!flag)
		{
			return new PartRating((num >= 24) ? PartTier.A : PartTier.B, text2 + ", " + Loc.T("pcdiag.ram.profileOff"));
		}
		return new PartRating((num >= 24) ? PartTier.S : PartTier.A, text2 + ", " + Loc.T("pcdiag.ram.profileOn"));
	}

	public static int ChannelCount(IReadOnlyList<RamStickInfo> sticks)
	{
		HashSet<char> hashSet = new HashSet<char>();
		foreach (RamStickInfo stick in sticks)
		{
			char c = '\0';
			if (stick.SlotName.Length > 0 && char.IsLetter(stick.SlotName[0]))
			{
				c = char.ToUpperInvariant(stick.SlotName[0]);
			}
			else
			{
				Match match = Regex.Match(stick.BankLabel ?? "", "CHANNEL\\s*([A-Z])", RegexOptions.IgnoreCase);
				if (match.Success)
				{
					c = char.ToUpperInvariant(match.Groups[1].Value[0]);
				}
			}
			if (c != '\0')
			{
				hashSet.Add(c);
			}
		}
		if (hashSet.Count <= 0)
		{
			return sticks.Count;
		}
		return hashSet.Count;
	}
}
