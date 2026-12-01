using System;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Roads;

public static class RoadSheetClassifier
{
	private const RegexOptions Opt = RegexOptions.Compiled | RegexOptions.CultureInvariant;

	private static readonly Regex Aux = new Regex("_(?:n|s|nm|nrm|spec|normal|bump)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex FarTail = new Regex("_s?lod_?\\d*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly (RoadPart Part, Regex Re)[] Rules = new (RoadPart, Regex)[4]
	{
		(RoadPart.Markings, new Regex("^(?:im|dc)_(?:gg)?roadmarkings\\d*[a-z]?$|^cs_rsl_ed_roadlines$|^cs_rsn_sl_freewaymrkings_\\d+$|^scrn_dtlsroadmarks$|^ch2_roads2?_(?:dark_)?(?:stripe|dotted)b?$|^ch1_rds_ea_stripe$|^cls_cs3_07_newroadmarkings\\d*$|^rnos_roadmarkings_\\d+$|^cs_rsn_sl_freewayarrows_\\d+$|^road_markings_d$|^po\\d_\\d+_ggroadmarkings$", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		(RoadPart.Sidewalk, new Regex("^(?:im|dc|lm|rsn_os|cm_vb|po1-04_hc|bh1_04_rsn_rls)_sidewalk_?\\d*[a-z]?$|^im_sidewalk_blend_\\d+$|^(?:im|dc)_kerbs\\d*[a-z]?$|^im_ss_kerb\\d+$|^cls_rn_chkerbs_\\d+$|^os_mlyt_kerbs_\\d+$|^tf_rsn_kerbs\\d+$|^rbm_kerb\\d+$|^cs_rn_tf_footpath\\d*$|^dc_pavement_plainsmall\\d+$|^ja_rn_hw_kerb$|^njdocksidewalk\\d*$|^ap\\d_fuckedkerbs(?:_blend)?$", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		(RoadPart.Dirt, new Regex("^cs_rsl_aa_dirttrack\\d*$|^cs_rsn_sl_agrdirttrack(?:_sandy)?\\d*$|^dc_gravel_road\\d*$|^cs_rsn_sm_dirtroad_\\d+[a-z]?$|^cs_rnad_dirtroad_\\d+[a-z]?$|^cs_dirttrack\\d*$", RegexOptions.Compiled | RegexOptions.CultureInvariant)),
		(RoadPart.Asphalt, new Regex("^im_road_\\d+[a-z]?(?:_new)?$|^(?:im|dc)_road_damage(?:_dirt)?_\\d+[a-z]?$|^im_road_edge_\\d+$|^(?:im|dc)_road_crossing_\\d+[a-z]?$|^dc_road_\\d+$|^plg_dc_road_\\d+$|^plg_im_road_snow_\\d+$|^im_freeway_road\\d*[a-z]?$|^mw_freeway_road\\d+flat(?:dk)?$|^dc_parking_tarmac_\\d+[a-z]?$|^im_roadblends\\d+$|^cs_rsn_sl_(?:road|roadb|roadc|townroad|tarmactrack|agrtarmactrack|tarmactrk|agrtarmactrk|freeway1|freewaytarmac|freewaycracks|freewayrumble|freewayedge)_?\\d*[a-z]?(?:_b|_forfr_mw)?$|^cs_rsl_ps_newtarmac_\\d+$|^cs_rsl_ed_freewayrumble_\\d+$|^et_tarmacbusted\\d*$|^rsn_et_road_\\d+[a-z]?$|^og_road_\\d+$|^rsn_am_road_stain_overlay_d$|^gg_decalroad$|^darktarmacsd_\\d+(?:_dustt?)?$|^cs_rsd_rb_road_\\d+$|^cs_rsd_jl_freeway_road\\d+$|^cs[1-6]_(?:paleto)?roads[a-d]?(?:_(?:tpage\\d+[a-z]?|junction_?\\d+|junc\\d+|hardshoulder|dusty\\d+|bridgetunnel|intf))?$|^cs2_slod\\d_roads$|^cs_rsn_road1(?:_junc)?$|^cs_rsd_jl_roadb_\\d+$|^ch[1-3]_roads?[a-z0-9_]*$|^ch3_rd\\d_road\\d+$|^ch1_rsd_jl_rd[a-z]\\d*$|^ch\\d_reb_roads_rumblestrip$|^ch\\d_\\d+[a-z]?_roadpatch$", RegexOptions.Compiled | RegexOptions.CultureInvariant))
	};

	private static readonly Regex AtlasRe = new Regex("^(?:fwy_\\d+_rd\\d+_slod|fwy_slod\\d[a-z]?|dt1_fwy_slod\\d|(?:bh|sc|id|vb)\\d?_rd_r\\d+_slod\\d?|(?:id|sp)\\d_rd_slod\\d?(?:_new)?(?:_[a-g])?|sp\\d_rd_\\d+_slod|bh\\d_rd_slod\\d[a-z]?|kt\\d_rd_slod[a-g]|plg_rd_slod(?:_[a-z]|sheet)|po\\d_rd_slod\\d?|hw\\d_lod_rd_slod\\d|vb_lod_roads_slod\\d|cs\\d_lod_roads_slod\\d|cs\\d_slod\\d_roads\\d?|cs\\d_rd_slod\\d_[a-z]|ap_roads_slod|ggnjdockroadslod|rsn_et_po\\d_\\d+_roadslod|po\\d_\\d+_road_superlod|cs\\d_roada_s?lod\\d|cs\\d_roads_a?slod\\d+blk_tar|cs\\d_roads_slod\\d_odds_ends|cs\\d_freeway\\d+s?lod\\d*|cs\\d_roads_freewaydrks?lod\\d*|cs\\d_roads_highway_\\d+_s?lod|cs\\d_roads_old_light_s?lod\\d?|cs\\d_roads_rumblestrip_s?lod\\d?|cs\\d_roads_dusty_lod|cs\\d_sliproad_s?lod\\d?|cs\\d_roadsb_(?:int[a-z]|island)_s?lod|cs\\d_roads_pb_junction_\\d+_s?lod|cs_rsn_road\\d_lod\\d_slod\\d|cs_rsn_sl_fwy\\d_\\d+_s?lod\\d?|cs_rsn_sl_tar_freeway_slod|ch\\d_freeway_road\\d+_slod\\d|gg_freeway_road\\d+_lod|im_freeway_road\\d+_gg_lod|im_freeway_road\\d+_+darkslod|im_road_\\d+[a-z]?_lod_gamma|im_road_\\d+_\\d+_lod|pim_road_\\d+_lod|plg_dc_road_new_lod|ja_rn_hw_(?:pave\\d*|road_edge)_lod|mw_freeway_road\\d+stain_s?lod\\d?|po\\d_\\d+_road(?:\\d+|_dam\\d+)_l|po\\d_\\d+_road_\\d+_lod|id\\d_\\d+_roadlod|darktarmacsd_\\d+_dustt?\\d?_lod|rsn_os_(?:crackedtarmac\\d+|beachtarmac_\\d+)_lod)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static RoadSheet? Classify(string textureName)
	{
		if (string.IsNullOrEmpty(textureName))
		{
			return null;
		}
		string text = textureName.ToLowerInvariant();
		RoadSheet roadSheet = Family(text);
		if ((object)roadSheet != null)
		{
			return roadSheet;
		}
		string text2;
		if (!text.StartsWith("nxg_", StringComparison.Ordinal))
		{
			text2 = text;
		}
		else
		{
			string text3 = text;
			text2 = text3.Substring(4, text3.Length - 4);
		}
		string text4 = text2;
		if (AtlasRe.IsMatch(text4))
		{
			return new RoadSheet(RoadPart.Asphalt, text4, Far: true, Atlas: true);
		}
		for (int num = text.Length - 3; num >= 6; num--)
		{
			if (char.IsLetter(text[num]))
			{
				string text5 = text.Substring(0, num);
				string text3 = text;
				int num2 = num;
				string text6 = text3.Substring(num2, text3.Length - num2);
				if (text6.Contains("_a") || text6.StartsWith(text5.Substring(0, Math.Min(text5.Length, 6)), StringComparison.Ordinal))
				{
					RoadSheet roadSheet2 = Family(text5);
					if ((object)roadSheet2 != null)
					{
						return roadSheet2;
					}
				}
			}
		}
		return null;
	}

	private static RoadSheet? Family(string name)
	{
		string text = name.TrimEnd('_');
		if (text.StartsWith("nxg_", StringComparison.Ordinal))
		{
			string text2 = text;
			text = text2.Substring(4, text2.Length - 4);
		}
		bool far = false;
		if (text.StartsWith("lod_", StringComparison.Ordinal))
		{
			far = true;
			string text2 = text;
			text = text2.Substring(4, text2.Length - 4);
		}
		if (Aux.IsMatch(FarTail.Replace(text, "")))
		{
			return null;
		}
		Match match = FarTail.Match(text);
		if (match.Success)
		{
			far = true;
			text = text.Substring(0, match.Index);
		}
		if (text.EndsWith("_h", StringComparison.Ordinal))
		{
			string text2 = text;
			text = text2.Substring(0, text2.Length - 2);
		}
		if (text.EndsWith("drk", StringComparison.Ordinal))
		{
			string text2 = text;
			text = text2.Substring(0, text2.Length - 3).TrimEnd('_');
		}
		else if (text.EndsWith("dark", StringComparison.Ordinal))
		{
			string text2 = text;
			text = text2.Substring(0, text2.Length - 4).TrimEnd('_');
		}
		if (text.StartsWith("cs2_slod", StringComparison.Ordinal))
		{
			far = true;
		}
		(RoadPart, Regex)[] rules = Rules;
		for (int i = 0; i < rules.Length; i++)
		{
			(RoadPart, Regex) tuple = rules[i];
			var (part, _) = tuple;
			if (tuple.Item2.IsMatch(text))
			{
				return new RoadSheet(part, text, far);
			}
		}
		return null;
	}
}
