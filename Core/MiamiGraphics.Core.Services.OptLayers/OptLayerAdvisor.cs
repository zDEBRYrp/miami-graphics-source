using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.OptLayers;

public static class OptLayerAdvisor
{
	public const long Gb = 1073741824L;

	public static OptLayerAdvice Advise(OptLayerHardware? hw)
	{
		if ((object)hw == null)
		{
			return new OptLayerAdvice(OptLayerTier.Mid, Array.Empty<string>(), "unknown");
		}
		OptLayerTier tier = OptLayerTier.Strong;
		string reason = null;
		if (hw.IntegratedOnly)
		{
			Lower(OptLayerTier.Weak, "igpu");
		}
		if (hw.VramMb > 0 && hw.VramMb < 3500)
		{
			Lower(OptLayerTier.Weak, "vram");
		}
		else if (hw.VramMb > 0 && hw.VramMb < 6000)
		{
			Lower(OptLayerTier.Mid, "vram");
		}
		if (hw.RamBytes > 0 && hw.RamBytes < 12884901888L)
		{
			Lower(OptLayerTier.Weak, "ram");
		}
		else if (hw.RamBytes > 0 && hw.RamBytes < 17179869184L)
		{
			Lower(OptLayerTier.Mid, "ram");
		}
		if (hw.Threads > 0 && hw.Threads < 6)
		{
			Lower(OptLayerTier.Weak, "cpu");
		}
		else if (hw.Threads > 0 && hw.Threads < 8)
		{
			Lower(OptLayerTier.Mid, "cpu");
		}
		if (hw.Laptop && tier > OptLayerTier.Weak)
		{
			tier--;
			if (reason == null)
			{
				reason = "laptop";
			}
		}
		List<string> list = new List<string>();
		switch (tier)
		{
		case OptLayerTier.Weak:
			list.AddRange(new string[8] { "grass", "litter", "shelves", "particles-ambient", "particles-region", "particles-collisions", "wheel-smoke", "particles-scripted" });
			break;
		case OptLayerTier.Mid:
			list.AddRange(new string[3] { "grass", "particles-ambient", "particles-region" });
			break;
		}
		if (hw.IntegratedOnly || (hw.VramMb > 0 && hw.VramMb <= 2048))
		{
			list.Add("textures-64");
		}
		else if (hw.VramMb > 0 && hw.VramMb <= 4096)
		{
			list.Add("textures-128");
		}
		return new OptLayerAdvice(tier, list, reason);
		void Lower(OptLayerTier t, string why)
		{
			if (t < tier)
			{
				tier = t;
				reason = why;
			}
		}
	}
}
