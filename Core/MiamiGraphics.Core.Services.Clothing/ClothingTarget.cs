using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Clothing;

public sealed class ClothingTarget
{
	public string Gender { get; set; }

	public int Prop { get; set; }

	public int Slot { get; set; }

	public int Id { get; set; }

	public string Folder { get; set; }

	public string Ydd { get; set; }

	public List<string> Alts { get; set; } = new List<string>();

	public List<ClothingTargetTexture> Textures { get; set; } = new List<ClothingTargetTexture>();

	public string Title { get; set; }

	public static bool IsArmorServiceVest(ClothingTarget? t)
	{
		if (t != null && string.Equals(t.Folder, "mp_m_freemode_01_mp_m_clothes_pack0", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(t.Ydd, "task_008_u.ydd", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}
}
