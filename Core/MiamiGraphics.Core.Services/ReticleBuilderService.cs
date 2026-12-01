using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public class ReticleBuilderService
{
	private sealed record ToolRun(int? ExitCode, IReadOnlyList<string> Output);

	public static readonly string[] DefaultTargetPaths = new string[2] { "x64/patch/data/cdimages/scaleform_generic.rpf/hud_reticle.gfx", "x64/data/cdimages/scaleform_generic.rpf/hud_reticle.gfx" };

	private static readonly string[] ReticleFrameMarkers = new string[10] { "WEAPON_PISTOL", "WEAPONTYPE_SMG", "WEAPONTYPE_RIFLE", "WEAPONTYPE_SHOTGUN", "WEAPONTYPE_SNIPER", "WEAPONTYPE_HEAVY", "WEAPONTYPE_THROWN", "WEAPONTYPE_MELEE", "SIMPLE_RETICLE", "SIMPLE_MP_RETICLE" };

	private const int ReticleMarkerThreshold = 4;

	private static readonly string[] HipFireFrames = new string[6] { "WEAPON_PISTOL", "WEAPONTYPE_SMG", "WEAPONTYPE_RIFLE", "WEAPONTYPE_SHOTGUN", "SIMPLE_RETICLE", "SIMPLE_MP_RETICLE" };

	public static readonly IReadOnlyDictionary<string, string> WeaponGroupFrames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["pistol"] = "WEAPON_PISTOL",
		["smg"] = "WEAPONTYPE_SMG",
		["rifle"] = "WEAPONTYPE_RIFLE",
		["shotgun"] = "WEAPONTYPE_SHOTGUN"
	};

	private static readonly IReadOnlyDictionary<string, string> WeaponGroupIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["pistol"] = "453432689",
		["smg"] = "1358501004",
		["rifle"] = "-1105352287",
		["shotgun"] = "1234424921"
	};

	private static readonly IReadOnlyDictionary<int, string> VanillaDimStyles = new Dictionary<int, string>
	{
		[2] = "225,225,225,50",
		[3] = "155,155,155,50"
	};

	public bool ToolFailed { get; private set; }

	public static bool LooksLikeReticleGfx(byte[]? raw)
	{
		string text = TryGetSwfBodyText(raw);
		if (text == null)
		{
			return false;
		}
		int num = 0;
		string[] reticleFrameMarkers = ReticleFrameMarkers;
		foreach (string value in reticleFrameMarkers)
		{
			if (text.IndexOf(value, StringComparison.Ordinal) >= 0 && ++num >= 4)
			{
				return true;
			}
		}
		return false;
	}

	internal static string? TryGetSwfBodyText(byte[]? raw)
	{
		if (raw == null || raw.Length < 64 || raw.Length > 33554432)
		{
			return null;
		}
		byte b = raw[0];
		byte b2 = raw[1];
		byte b3 = raw[2];
		bool flag = (b == 70 && b2 == 87 && b3 == 83) || (b == 71 && b2 == 70 && b3 == 88);
		bool flag2 = (b == 67 && b2 == 87 && b3 == 83) || (b == 67 && b2 == 70 && b3 == 88);
		if (!flag && !flag2)
		{
			return null;
		}
		try
		{
			if (flag)
			{
				return Encoding.Latin1.GetString(raw);
			}
			using MemoryStream stream = new MemoryStream(raw, 8, raw.Length - 8, writable: false);
			using ZLibStream zLibStream = new ZLibStream(stream, CompressionMode.Decompress);
			using MemoryStream memoryStream = new MemoryStream();
			zLibStream.CopyTo(memoryStream, 81920);
			return Encoding.Latin1.GetString(memoryStream.GetBuffer(), 0, (int)memoryStream.Length);
		}
		catch
		{
			return null;
		}
	}

	public byte[]? Build(byte[] baseGfxBytes, ReticleBuildSpec spec, string javaExe, string ffdecJar, out string? error)
	{
		return Build(baseGfxBytes, spec, null, javaExe, ffdecJar, out error);
	}

	public byte[]? Build(byte[] baseGfxBytes, ReticleBuildSpec spec, IReadOnlyDictionary<string, ReticleBuildSpec>? weaponSpecs, string javaExe, string ffdecJar, out string? error)
	{
		byte[] array = FxHudPrimary.TryReticle(baseGfxBytes, spec, weaponSpecs);
		if (array != null)
		{
			error = null;
			ToolFailed = false;
			return array;
		}
		return BuildWithFfdec(baseGfxBytes, spec, weaponSpecs, javaExe, ffdecJar, out error);
	}

	public byte[]? BuildWithFfdec(byte[] baseGfxBytes, ReticleBuildSpec spec, IReadOnlyDictionary<string, ReticleBuildSpec>? weaponSpecs, string javaExe, string ffdecJar, out string? error)
	{
		HudCoreShadow.Ticket? t = HudCoreShadow.StartReticle(baseGfxBytes, spec, weaponSpecs);
		Stopwatch stopwatch = Stopwatch.StartNew();
		byte[] array = BuildViaFfdec(baseGfxBytes, spec, weaponSpecs, javaExe, ffdecJar, out error);
		HudCoreShadow.Finish(t, array, error, stopwatch.ElapsedMilliseconds);
		return array;
	}

	private byte[]? BuildViaFfdec(byte[] baseGfxBytes, ReticleBuildSpec spec, IReadOnlyDictionary<string, ReticleBuildSpec>? weaponSpecs, string javaExe, string ffdecJar, out string? error)
	{
		error = null;
		ToolFailed = false;
		string text = Path.Combine(Path.GetTempPath(), "ReticleBuild_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			spec = Clamp(spec);
			HashSet<string> overriddenFrames = new HashSet<string>(StringComparer.Ordinal);
			List<(ReticleBuildSpec, string[])> list = new List<(ReticleBuildSpec, string[])>();
			if (weaponSpecs != null)
			{
				foreach (KeyValuePair<string, ReticleBuildSpec> weaponSpec in weaponSpecs)
				{
					if (WeaponGroupFrames.TryGetValue(weaponSpec.Key, out string value) && overriddenFrames.Add(value))
					{
						list.Add((Clamp(weaponSpec.Value), new string[1] { value }));
					}
				}
			}
			string[] item = HipFireFrames.Where((string f) => !overriddenFrames.Contains(f)).ToArray();
			list.Insert(0, (spec, item));
			string text2 = Path.Combine(text, "t.swf");
			File.WriteAllBytes(text2, baseGfxBytes);
			SwapGfxHeader(text2, toSwf: true);
			string path = text2;
			if (list.Any(((ReticleBuildSpec Spec, string[] Frames) g) => HasGeometry(g.Spec) && g.Frames.Length != 0))
			{
				string path2 = Path.Combine(text, "t.xml");
				ToolRun run = RunProcess(javaExe, $"-jar {Q(ffdecJar)} -swf2xml {Q(text2)} {Q(path2)}");
				if (!File.Exists(path2))
				{
					error = ToolError(run, javaExe, "error.ffdecSwf2XmlNoXml");
					return null;
				}
				string xml = File.ReadAllText(path2);
				string text3 = SynthesizeShapes(ref xml, list);
				if (text3 != null)
				{
					error = text3;
					return null;
				}
				string path3 = Path.Combine(text, "gen.xml");
				File.WriteAllText(path3, xml);
				path = Path.Combine(text, "shaped.swf");
				ToolRun run2 = RunProcess(javaExe, $"-jar {Q(ffdecJar)} -xml2swf {Q(path3)} {Q(path)}");
				if (!File.Exists(path))
				{
					error = ToolError(run2, javaExe, "error.ffdecXml2SwfNoSwf");
					return null;
				}
			}
			string path4 = Path.Combine(text, "scripts");
			Directory.CreateDirectory(path4);
			ToolRun run3 = RunProcess(javaExe, $"-jar {Q(ffdecJar)} -export script {Q(path4)} {Q(path)}");
			string text4 = Directory.GetFiles(path4, "HUD_RETICLE.as", SearchOption.AllDirectories).FirstOrDefault();
			if (text4 == null)
			{
				error = ToolError(run3, javaExe, "error.hudReticleAsNotFound");
				return null;
			}
			string s = File.ReadAllText(text4);
			string text5 = ApplyScriptEdits(ref s, spec, weaponSpecs);
			if (text5 != null)
			{
				error = text5;
				return null;
			}
			s = ReticleAnimScript.Apply(s, spec.Anim, spec.Reload, spec.HitMarkerOff);
			File.WriteAllText(text4, s);
			string text6 = Path.Combine(text, "final.swf");
			ToolRun run4 = RunProcess(javaExe, $"-jar {Q(ffdecJar)} -importScript {Q(path)} {Q(text6)} {Q(path4)}");
			if (!File.Exists(text6))
			{
				error = ToolError(run4, javaExe, "error.ffdecImportScriptNoFileAs");
				return null;
			}
			SwapGfxHeader(text6, toSwf: false);
			byte[] array = File.ReadAllBytes(text6);
			if (array.Length < 10000 || array[0] != 71 || array[1] != 70 || array[2] != 88)
			{
				error = Loc.T("error.builtGfxFailedCheck", ("len", array.Length));
				return null;
			}
			return array;
		}
		catch (Exception ex)
		{
			error = ex.GetType().Name + ": " + ex.Message;
			return null;
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static ReticleBuildSpec Clamp(ReticleBuildSpec s)
	{
		return s with
		{
			DotSize = Math.Clamp(s.DotSize, 0.0, 10.0),
			Gap = Math.Clamp(s.Gap, 0.0, 40.0),
			Length = Math.Clamp(s.Length, 0.0, 50.0),
			Thickness = Math.Clamp(s.Thickness, 0.5, 14.0),
			Tilt = Math.Clamp(s.Tilt, 0.0, 45.0),
			OutlineWidth = Math.Clamp(s.OutlineWidth, 0.0, 6.0),
			Opacity = Math.Clamp(s.Opacity, 0, 100),
			Scale = Math.Clamp(s.Scale, 50, 200),
			HipfireSeconds = Math.Clamp(s.HipfireSeconds, 0.0, 30.0),
			RingRadius = Math.Clamp(s.RingRadius, 3.0, 40.0),
			RingThickness = Math.Clamp(s.RingThickness, 0.5, 8.0),
			Shape = s.Shape?.Clamped()
		};
	}

	private static bool HasGeometry(ReticleBuildSpec s)
	{
		if (!HasArms(s) && (!s.Dot || !(s.DotSize > 0.0)) && (!s.Ring || !(s.RingRadius > 0.0) || !(s.RingThickness > 0.0)))
		{
			return s.ShapeOrDefault.HasExtras;
		}
		return true;
	}

	private static bool HasArms(ReticleBuildSpec s)
	{
		ReticleShapeSpec shapeOrDefault = s.ShapeOrDefault;
		if (s.Length > 0.0 && s.Thickness > 0.0)
		{
			if (!shapeOrDefault.ArmTop && !shapeOrDefault.ArmRight && !shapeOrDefault.ArmBottom)
			{
				return shapeOrDefault.ArmLeft;
			}
			return true;
		}
		return false;
	}

	private static string? SynthesizeShapes(ref string xml, List<(ReticleBuildSpec Spec, string[] Frames)> groups)
	{
		MatchCollection matchCollection = Regex.Matches(xml, "<item type=\"DefineSpriteTag\"[^>]*spriteId=\"(\\d+)\"[^>]*>");
		int num = -1;
		for (int i = 0; i < matchCollection.Count; i++)
		{
			int index = matchCollection[i].Index;
			int num2 = ((i + 1 < matchCollection.Count) ? matchCollection[i + 1].Index : xml.Length);
			if (Regex.Matches(xml.Substring(index, num2 - index), "FrameLabelTag[^>]*name=\"WEAPON").Count >= 5)
			{
				num = index;
				break;
			}
		}
		if (num < 0)
		{
			return Loc.T("error.weaponMarkedSpriteNotFound");
		}
		int num3 = 0;
		foreach (Match item3 in Regex.Matches(xml, "(?:spriteId|shapeId|characterID|characterId|fontId)=\"(\\d+)\""))
		{
			num3 = Math.Max(num3, int.Parse(item3.Groups[1].Value, CultureInfo.InvariantCulture));
		}
		int num4 = num3 + 10;
		StringBuilder stringBuilder = new StringBuilder();
		List<(string, int)> list = new List<(string, int)>();
		foreach (var (reticleBuildSpec, array) in groups)
		{
			if (array.Length != 0 && HasGeometry(reticleBuildSpec))
			{
				bool hasArms = HasArms(reticleBuildSpec);
				bool hasDot = reticleBuildSpec.Dot && reticleBuildSpec.DotSize > 0.0;
				bool hasRing = reticleBuildSpec.Ring && reticleBuildSpec.RingRadius > 0.0 && reticleBuildSpec.RingThickness > 0.0;
				int armShapeId = num4;
				int armSpriteId = num4 + 1;
				int dotShapeId = num4 + 2;
				int dotSpriteId = num4 + 3;
				int ringShapeId = num4 + 4;
				int ringSpriteId = num4 + 5;
				int num5 = num4 + 6;
				int extraShapeId = num4 + 7;
				int extraSpriteId = num4 + 8;
				num4 += 10;
				stringBuilder.Append(BuildReticleCharactersXml(reticleBuildSpec, hasArms, hasDot, hasRing, armShapeId, armSpriteId, dotShapeId, dotSpriteId, ringShapeId, ringSpriteId, num5, extraShapeId, extraSpriteId));
				stringBuilder.Append("\n    ");
				string[] array2 = array;
				foreach (string item in array2)
				{
					list.Add((item, num5));
				}
			}
		}
		if (stringBuilder.Length == 0)
		{
			return Loc.T("error.noGeometryToSynthesize");
		}
		xml = xml.Substring(0, num) + stringBuilder?.ToString() + xml.Substring(num);
		int num6 = 0;
		foreach (var item4 in list)
		{
			string item2 = item4.Item1;
			int container = item4.Item2;
			Regex regex = new Regex("(<item type=\"FrameLabelTag\"[^>]*name=\"" + Regex.Escape(item2) + "\"[^>]*/>\\s*<item type=\"PlaceObject2Tag\" characterId=\")(\\d+)(\")");
			string text = xml;
			xml = regex.Replace(xml, (Match m) => m.Groups[1].Value + container + m.Groups[3].Value, 1);
			if ((object)text != xml && text != xml)
			{
				num6++;
			}
		}
		if (num6 == 0)
		{
			return Loc.T("error.noWeaponFrameRedirected");
		}
		return null;
	}

	private static string BuildReticleCharactersXml(ReticleBuildSpec spec, bool hasArms, bool hasDot, bool hasRing, int armShapeId, int armSpriteId, int dotShapeId, int dotSpriteId, int ringShapeId, int ringSpriteId, int containerId, int extraShapeId = 0, int extraSpriteId = 0)
	{
		int num = tw(spec.Thickness);
		int num2 = tw(spec.Length);
		int num3 = (spec.Outline ? tw(spec.OutlineWidth) : 0);
		int num4 = tw(spec.Gap);
		double num5 = (double)tw(spec.DotSize) / 2.0;
		(int, int, int, int) tuple = ReticleGeometry.OutlineFill(spec, ParseHex(spec.ColorMain, (r: 255, g: 255, b: 255)));
		double owPx = (spec.Outline ? spec.OutlineWidth : 0.0);
		ReticleShapeSpec shapeOrDefault = spec.ShapeOrDefault;
		List<string> list = new List<string>();
		if (hasArms)
		{
			List<(int, int, int, int)> list2 = new List<(int, int, int, int)>();
			StringBuilder stringBuilder = new StringBuilder();
			if (num3 > 0)
			{
				list2.Add(tuple);
				stringBuilder.Append(RectPath(-(num / 2 + num3), 0, num / 2 + num3, num2 + 2 * num3, 1));
				list2.Add((255, 255, 255, 255));
				stringBuilder.Append(RectPath(-num / 2, num3, num / 2, num3 + num2, 2));
			}
			else
			{
				list2.Add((255, 255, 255, 255));
				stringBuilder.Append(RectPath(-num / 2, 0, num / 2, num2, 1));
			}
			list.Add(DefineShape3(armShapeId, -(num / 2 + num3), num / 2 + num3, 0, num2 + 2 * num3, list2, stringBuilder.ToString()));
			list.Add(DefineSprite(armSpriteId, Place(armShapeId, 2, null, Identity())));
		}
		if (hasDot)
		{
			List<ReticleGeometry.Contour> list3 = ReticleGeometry.Dot(spec);
			if (list3 != null)
			{
				list.Add(PolyShape(dotShapeId, list3, num3, owPx, tuple));
				list.Add(DefineSprite(dotSpriteId, Place(dotShapeId, 2, null, Identity())));
				goto IL_02bf;
			}
		}
		if (hasDot)
		{
			List<(int, int, int, int)> list4 = new List<(int, int, int, int)>();
			StringBuilder stringBuilder2 = new StringBuilder();
			if (num3 > 0)
			{
				list4.Add(tuple);
				stringBuilder2.Append(CirclePath(num5 + (double)num3, 1));
				list4.Add((255, 255, 255, 255));
				stringBuilder2.Append(CirclePath(num5, 2));
			}
			else
			{
				list4.Add((255, 255, 255, 255));
				stringBuilder2.Append(CirclePath(num5, 1));
			}
			int num6 = (int)Math.Round(num5 + (double)num3);
			list.Add(DefineShape3(dotShapeId, -num6, num6, -num6, num6, list4, stringBuilder2.ToString()));
			list.Add(DefineSprite(dotSpriteId, Place(dotShapeId, 2, null, Identity())));
		}
		goto IL_02bf;
		IL_0467:
		List<ReticleGeometry.Contour> list5 = ReticleGeometry.Extras(spec);
		if (list5.Count > 0)
		{
			list.Add(PolyShape(extraShapeId, list5, num3, owPx, tuple));
			list.Add(DefineSprite(extraSpriteId, Place(extraShapeId, 2, null, Identity())));
		}
		double num7 = (spec.Tilt + shapeOrDefault.Rotation) * Math.PI / 180.0;
		double num8 = Math.Cos(num7);
		double num9 = Math.Sin(num7);
		(double, double, double, double, double, double)[] array = new (double, double, double, double, double, double)[4]
		{
			(-1.0, -1.0, 0.0, 0.0, 0.0, -num4),
			(0.0, 0.0, -1.0, 1.0, num4, 0.0),
			(1.0, 1.0, 0.0, 0.0, 0.0, num4),
			(0.0, 0.0, 1.0, -1.0, -num4, 0.0)
		};
		StringBuilder stringBuilder3 = new StringBuilder();
		stringBuilder3.Append("<item type=\"DoActionTag\" actionBytes=\"0700\" forceWriteAsLong=\"true\"/>");
		bool[] array2 = new bool[4] { shapeOrDefault.ArmTop, shapeOrDefault.ArmRight, shapeOrDefault.ArmBottom, shapeOrDefault.ArmLeft };
		if (hasArms)
		{
			for (int i = 0; i < 4; i++)
			{
				if (array2[i])
				{
					(double, double, double, double, double, double) tuple2 = array[i];
					(double, double, double, double, double, double) m = (num8 * tuple2.Item1 - num9 * tuple2.Item3, num9 * tuple2.Item4 + num8 * tuple2.Item2, num9 * tuple2.Item1 + num8 * tuple2.Item3, num8 * tuple2.Item4 - num9 * tuple2.Item2, num8 * tuple2.Item5 - num9 * tuple2.Item6, num9 * tuple2.Item5 + num8 * tuple2.Item6);
					stringBuilder3.Append(Place(armSpriteId, 1 + i * 3, null, m));
				}
			}
		}
		if (hasRing)
		{
			stringBuilder3.Append(Place(ringSpriteId, 15, null, Identity()));
		}
		if (list5.Count > 0)
		{
			stringBuilder3.Append(Place(extraSpriteId, 17, null, Identity()));
		}
		if (hasDot)
		{
			stringBuilder3.Append(Place(dotSpriteId, 20, "reticleCenterMC", Identity()));
		}
		list.Add($"<item type=\"DefineSpriteTag\" forceWriteAsLong=\"true\" frameCount=\"1\" hasEndTag=\"true\" spriteId=\"{containerId}\">\n      <subTags>{stringBuilder3}<item type=\"ShowFrameTag\" forceWriteAsLong=\"false\"/></subTags>\n" + "    </item>");
		return string.Join("\n    ", list);
		IL_02bf:
		if (hasRing)
		{
			List<ReticleGeometry.Contour> list6 = ReticleGeometry.Ring(spec);
			if (list6 != null)
			{
				list.Add(PolyShape(ringShapeId, list6, num3, owPx, tuple));
				list.Add(DefineSprite(ringSpriteId, Place(ringShapeId, 2, null, Identity())));
				goto IL_0467;
			}
		}
		if (hasRing)
		{
			double num10 = tw(spec.RingRadius);
			double num11 = tw(spec.RingThickness);
			List<(int, int, int, int)> list7 = new List<(int, int, int, int)>();
			StringBuilder stringBuilder4 = new StringBuilder();
			if (num3 > 0)
			{
				list7.Add(tuple);
				stringBuilder4.Append(RingPath(num10 + num11 / 2.0 + (double)num3, num10 - num11 / 2.0 - (double)num3, 1));
				list7.Add((255, 255, 255, 255));
				stringBuilder4.Append(RingPath(num10 + num11 / 2.0, num10 - num11 / 2.0, 2));
			}
			else
			{
				list7.Add((255, 255, 255, 255));
				stringBuilder4.Append(RingPath(num10 + num11 / 2.0, num10 - num11 / 2.0, 1));
			}
			int num12 = (int)Math.Round(num10 + num11 / 2.0 + (double)num3);
			list.Add(DefineShape3(ringShapeId, -num12, num12, -num12, num12, list7, stringBuilder4.ToString()));
			list.Add(DefineSprite(ringSpriteId, Place(ringShapeId, 2, null, Identity())));
		}
		goto IL_0467;
		static int tw(double px)
		{
			return (int)Math.Round(px * 20.0);
		}
	}

	private static string PolyShape(int id, List<ReticleGeometry.Contour> cs, int ow, double owPx, (int r, int g, int b, int a) outlineFill)
	{
		List<(List<(int, int)>, bool)> list = ReticleGeometry.ToTwips(cs);
		List<(int, int, int, int)> list2 = new List<(int, int, int, int)>();
		StringBuilder stringBuilder = new StringBuilder();
		List<(List<(int, int)>, bool)> list4;
		if (ow > 0)
		{
			List<(List<(int, int)>, bool)> list3 = ReticleGeometry.ToTwips(ReticleGeometry.Outlined(cs, owPx));
			list2.Add(outlineFill);
			list2.Add((255, 255, 255, 255));
			AppendContours(stringBuilder, list3, 1);
			AppendContours(stringBuilder, list, 2);
			list4 = list3;
		}
		else
		{
			list2.Add((255, 255, 255, 255));
			AppendContours(stringBuilder, list, 1);
			list4 = list;
		}
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		foreach (var item3 in list4)
		{
			foreach (var item4 in item3.Item1)
			{
				int item = item4.Item1;
				int item2 = item4.Item2;
				num = Math.Min(num, item);
				num2 = Math.Max(num2, item);
				num3 = Math.Min(num3, item2);
				num4 = Math.Max(num4, item2);
			}
		}
		return DefineShape3(id, num, num2, num3, num4, list2, stringBuilder.ToString());
	}

	private static void AppendContours(StringBuilder rec, List<(List<(int X, int Y)> Pts, bool Hole)> cs, int fill)
	{
		foreach (var (list, flag) in cs)
		{
			var (num, num2) = list[0];
			rec.Append(StyleChange(num, num2, flag ? ((int?)null) : new int?(fill)));
			int num3 = num;
			int num4 = num2;
			foreach (var (num5, num6) in list.Skip(1).Append((num, num2)))
			{
				rec.Append(Straight(num5 - num3, num6 - num4));
				num3 = num5;
				num4 = num6;
			}
		}
	}

	private static int SignedBits(int v)
	{
		if (v == 0)
		{
			return 2;
		}
		int i;
		for (i = 1; -(1L << i - 1) > v || v > (1L << i - 1) - 1; i++)
		{
		}
		return Math.Max(i, 2);
	}

	private static int MaxBits(params int[] vals)
	{
		return ((IEnumerable<int>)vals).Max((Func<int, int>)SignedBits);
	}

	private static string StyleChange(int? moveX, int? moveY, int? fill)
	{
		bool hasValue = moveX.HasValue;
		int num = (hasValue ? Math.Max(SignedBits(moveX.Value), SignedBits(moveY.Value)) : 0);
		return "<item type=\"StyleChangeRecord\" fillStyle0=\"0\" fillStyle1=\"" + fill.GetValueOrDefault() + "\" lineStyle=\"0\" moveBits=\"" + num + "\" moveDeltaX=\"" + moveX.GetValueOrDefault() + "\" moveDeltaY=\"" + moveY.GetValueOrDefault() + "\" numFillBits=\"0\" numLineBits=\"0\" stateFillStyle0=\"false\" stateFillStyle1=\"" + fill.HasValue.ToString().ToLowerInvariant() + "\" stateLineStyle=\"false\" stateMoveTo=\"" + hasValue.ToString().ToLowerInvariant() + "\" stateNewStyles=\"false\"/>";
	}

	private static string Straight(int dx, int dy)
	{
		if (dx == 0 && dy == 0)
		{
			return "";
		}
		int num = Math.Max(MaxBits(dx, dy) - 2, 0);
		bool flag = dx != 0 && dy != 0;
		return "<item type=\"StraightEdgeRecord\" deltaX=\"" + dx + "\" deltaY=\"" + dy + "\" generalLineFlag=\"" + flag.ToString().ToLowerInvariant() + "\" numBits=\"" + num + "\" vertLineFlag=\"" + (!flag && dx == 0).ToString().ToLowerInvariant() + "\"/>";
	}

	private static string Curved(int cdx, int cdy, int adx, int ady)
	{
		int num = Math.Max(MaxBits(cdx, cdy, adx, ady) - 2, 0);
		return "<item type=\"CurvedEdgeRecord\" anchorDeltaX=\"" + adx + "\" anchorDeltaY=\"" + ady + "\" controlDeltaX=\"" + cdx + "\" controlDeltaY=\"" + cdy + "\" numBits=\"" + num + "\"/>";
	}

	private static string RectPath(int x0, int y0, int x1, int y1, int fill)
	{
		return StyleChange(x0, y0, fill) + Straight(x1 - x0, 0) + Straight(0, y1 - y0) + Straight(x0 - x1, 0) + Straight(0, y0 - y1);
	}

	private static string CirclePath(double r, int fill)
	{
		return CirclePath(r, fill, 1);
	}

	private static string CirclePath(double r, int? fill, int dir)
	{
		double num = r / Math.Cos(Math.PI / 8.0);
		StringBuilder stringBuilder = new StringBuilder(StyleChange((int)Math.Round(r), 0, fill));
		int num2 = (int)Math.Round(r);
		int num3 = 0;
		for (int i = 0; i < 8; i++)
		{
			double num4 = (double)dir * ((double)(45 * i) + 22.5) * Math.PI / 180.0;
			double num5 = (double)dir * 45.0 * (double)(i + 1) * Math.PI / 180.0;
			int num6 = (int)Math.Round(num * Math.Cos(num4)) - num2;
			int num7 = (int)Math.Round(num * Math.Sin(num4)) - num3;
			num2 += num6;
			num3 += num7;
			int num8 = ((i == 7) ? ((int)Math.Round(r)) : ((int)Math.Round(r * Math.Cos(num5))));
			int num9 = ((i != 7) ? ((int)Math.Round(r * Math.Sin(num5))) : 0);
			int num10 = num8 - num2;
			int num11 = num9 - num3;
			num2 += num10;
			num3 += num11;
			stringBuilder.Append(Curved(num6, num7, num10, num11));
		}
		return stringBuilder.ToString();
	}

	private static string RingPath(double outerR, double innerR, int fill)
	{
		if (innerR < 1.0)
		{
			return CirclePath(outerR, fill);
		}
		return CirclePath(outerR, fill, 1) + CirclePath(innerR, null, -1);
	}

	private static string DefineShape3(int id, int xmin, int xmax, int ymin, int ymax, List<(int r, int g, int b, int a)> fills, string records)
	{
		int value = MaxBits(xmin, xmax, ymin, ymax);
		string value2 = string.Concat(fills.Select(((int r, int g, int b, int a) f) => "<item type=\"FILLSTYLE\" bitmapId=\"0\" fillStyleType=\"0\"><color type=\"RGBA\" alpha=\"" + f.a + "\" blue=\"" + f.b + "\" green=\"" + f.g + "\" red=\"" + f.r + "\"/></item>"));
		int value3 = Math.Max(1, (int)Math.Ceiling(Math.Log2(fills.Count + 1)));
		return $"<item type=\"DefineShape3Tag\" forceWriteAsLong=\"true\" shapeId=\"{id}\">\n      <shapeBounds type=\"RECT\" Xmax=\"{xmax}\" Xmin=\"{xmin}\" Ymax=\"{ymax}\" Ymin=\"{ymin}\" nbits=\"{value}\"/>\n      <shapes type=\"SHAPEWITHSTYLE\" numFillBits=\"{value3}\" numLineBits=\"0\">\n        <fillStyles type=\"FILLSTYLEARRAY\"><fillStyles>{value2}</fillStyles></fillStyles>\n" + "        <lineStyles type=\"LINESTYLEARRAY\"><lineStyles/><lineStyles2/></lineStyles>\n        <shapeRecords>" + records + "<item type=\"EndShapeRecord\" endOfShape=\"0\"/></shapeRecords>\n      </shapes>\n    </item>";
	}

	private static (double sx, double sy, double r0, double r1, double tx, double ty) Identity()
	{
		return (sx: 1.0, sy: 1.0, r0: 0.0, r1: 0.0, tx: 0.0, ty: 0.0);
	}

	private static string MatrixXml((double sx, double sy, double r0, double r1, double tx, double ty) m)
	{
		bool flag = !(Math.Abs(m.sx - 1.0) < 1E-09) || !(Math.Abs(m.sy - 1.0) < 1E-09);
		bool flag2 = !(Math.Abs(m.r0) < 1E-09) || !(Math.Abs(m.r1) < 1E-09);
		return "<matrix type=\"MATRIX\" hasRotate=\"" + flag2.ToString().ToLowerInvariant() + "\" hasScale=\"" + flag.ToString().ToLowerInvariant() + "\" nRotateBits=\"0\" nScaleBits=\"0\" nTranslateBits=\"0\" rotateSkew0=\"" + (flag2 ? F(m.r0) : "0.0") + "\" rotateSkew1=\"" + (flag2 ? F(m.r1) : "0.0") + "\" scaleX=\"" + (flag ? F(m.sx) : "0.0") + "\" scaleY=\"" + (flag ? F(m.sy) : "0.0") + "\" translateX=\"" + (int)Math.Round(m.tx) + "\" translateY=\"" + (int)Math.Round(m.ty) + "\"/>";
		static string F(double v)
		{
			return v.ToString("0.######", CultureInfo.InvariantCulture);
		}
	}

	private static string Place(int charId, int depth, string? name, (double sx, double sy, double r0, double r1, double tx, double ty) m)
	{
		return "<item type=\"PlaceObject2Tag\" characterId=\"" + charId + "\" clipDepth=\"0\" depth=\"" + depth + "\" forceWriteAsLong=\"true\" " + ((name != null) ? ("name=\"" + name + "\" ") : "") + "placeFlagHasCharacter=\"true\" placeFlagHasClipActions=\"false\" placeFlagHasClipDepth=\"false\" placeFlagHasColorTransform=\"false\" placeFlagHasMatrix=\"true\" placeFlagHasName=\"" + (name != null).ToString().ToLowerInvariant() + "\" placeFlagHasRatio=\"false\" placeFlagMove=\"false\" ratio=\"0\">\n      " + MatrixXml(m) + "\n    </item>";
	}

	private static string DefineSprite(int id, string inner)
	{
		return $"<item type=\"DefineSpriteTag\" forceWriteAsLong=\"true\" frameCount=\"1\" hasEndTag=\"true\" spriteId=\"{id}\">\n      <subTags>{inner}<item type=\"ShowFrameTag\" forceWriteAsLong=\"false\"/></subTags>\n" + "    </item>";
	}

	private static string? ApplyScriptEdits(ref string s, ReticleBuildSpec spec, IReadOnlyDictionary<string, ReticleBuildSpec>? weaponSpecs = null)
	{
		s = ReticleAnimScript.Strip(s);
		(int r, int g, int b) tuple = ParseHex(spec.ColorMain, (r: 255, g: 255, b: 255));
		int item = tuple.r;
		int item2 = tuple.g;
		int item3 = tuple.b;
		int alpha = spec.Opacity;
		string main = $"{item},{item2},{item3}";
		bool colourDone = false;
		s = new Regex("this\\.DEFAULT_COLOUR = \\[\\d+,\\d+,\\d+,\\d+\\];").Replace(s, (Match _) =>
		{
			colourDone = true;
			return $"this.DEFAULT_COLOUR = [{main},{alpha}];";
		}, 1);
		if (!colourDone)
		{
			return Loc.T("error.defaultColourNotFound");
		}
		(int r, int g, int b) tuple2 = ParseHex(spec.ColorAds, (r: 255, g: 28, b: 33));
		int item4 = tuple2.r;
		int item5 = tuple2.g;
		int item6 = tuple2.b;
		string ads = $"{item4},{item5},{item6}";
		s = Regex.Replace(s, "(this\\.reticleMC\\.reticle\\.gotoAndStop\\(2\\);\\s*[\\r\\n]+\\s*com\\.rockstargames\\.ui\\.utils\\.Colour\\.Colourise\\(this\\.reticleMC\\.reticle,)\\d+,\\d+,\\d+,\\d+(\\))", (Match m) => m.Groups[1].Value + ads + "," + alpha + m.Groups[2].Value);
		Match match = Regex.Match(s, "this\\.STYLES = \\[([^\\]]*)\\];");
		if (match.Success)
		{
			string[] array = match.Groups[1].Value.Split(',');
			if (array.Length > 1)
			{
				string text = array[1].Trim();
				if (Regex.IsMatch(text, "^_loc\\d+_$"))
				{
					s = new Regex("(var\\s+" + Regex.Escape(text) + "\\s*=\\s*\\[)\\d+,\\d+,\\d+,\\d+(\\];)").Replace(s, (Match m) => m.Groups[1].Value + ads + "," + alpha + m.Groups[2].Value, 1);
				}
			}
		}
		s = ApplyReloadLook(s, spec, main, alpha);
		int num = s.IndexOf("if(this.IsUsingRemotePlay)", StringComparison.Ordinal);
		Regex regex = new Regex("this\\.dotScaler = \\d+ \\* (_loc\\d+_);");
		bool flag = false;
		if (num >= 0)
		{
			int num2 = Math.Min(s.Length, num + 400);
			string text2 = s.Substring(num, num2 - num);
			MatchCollection matchCollection = regex.Matches(text2);
			if (matchCollection.Count >= 2)
			{
				int value = (int)Math.Round((double)spec.Scale * 1.5);
				string text3 = text2;
				text3 = text3.Remove(matchCollection[1].Index, matchCollection[1].Length).Insert(matchCollection[1].Index, $"this.dotScaler = {spec.Scale} * {matchCollection[1].Groups[1].Value};");
				text3 = text3.Remove(matchCollection[0].Index, matchCollection[0].Length).Insert(matchCollection[0].Index, $"this.dotScaler = {value} * {matchCollection[0].Groups[1].Value};");
				s = s.Substring(0, num) + text3 + s.Substring(num2);
				flag = true;
			}
		}
		if (!flag)
		{
			s = regex.Replace(s, (Match m) => $"this.dotScaler = {spec.Scale} * {m.Groups[1].Value};");
		}
		int num3 = s.IndexOf("function SET_RETICLE_VISIBLE(params)", StringComparison.Ordinal);
		if (num3 < 0)
		{
			return Loc.T("error.setReticleVisibleNotFound");
		}
		int num4 = s.IndexOf('{', num3);
		if (num4 < 0)
		{
			return Loc.T("error.setReticleVisibleBodyNotFound");
		}
		int num5 = 0;
		int num6;
		for (num6 = num4; num6 < s.Length; num6++)
		{
			if (s[num6] == '{')
			{
				num5++;
			}
			else if (s[num6] == '}')
			{
				num5--;
				if (num5 == 0)
				{
					break;
				}
			}
		}
		if (num5 != 0)
		{
			return Loc.T("error.setReticleVisibleUnbalanced");
		}
		int? hideDelayMs = spec.HideDelayMs;
		string text4;
		if (hideDelayMs.HasValue)
		{
			text4 = "function SET_RETICLE_VISIBLE(params)\n   {\n      var _loc2_ = params[0];\n      if(_loc2_)\n      {\n         this.mgHideAt = undefined;\n         this.CONTENT._visible = true;\n      }\n      else if(this.CONTENT._visible)\n      {\n         if(this.mgHideAt == undefined)\n         {\n            this.mgHideAt = getTimer() + " + hideDelayMs.GetValueOrDefault().ToString(CultureInfo.InvariantCulture) + ";\n         }\n         var _mgW = this.CONTENT.mgVisMC;\n         if(_mgW == undefined)\n         {\n            _mgW = this.CONTENT.createEmptyMovieClip(\"mgVisMC\",1047030);\n         }\n         _mgW.mgOwner = this;\n         _mgW.onEnterFrame = function()\n         {\n            var _mgO = this.mgOwner;\n            if(_mgO.mgHideAt != undefined && getTimer() >= _mgO.mgHideAt)\n            {\n               _mgO.mgHideAt = undefined;\n               _mgO.CONTENT._visible = false;\n            }\n         };\n      }\n      this.hitmarker.gotoAndStop(0);\n      this.reticleMC.hitmarkerMC.gotoAndStop(0);\n   }";
		}
		else
		{
			text4 = (spec.Permanent ? "function SET_RETICLE_VISIBLE(params)\n   {\n      var _loc2_ = params[0];\n      this.CONTENT._visible = true;\n      this.hitmarker.gotoAndStop(0);\n      this.reticleMC.hitmarkerMC.gotoAndStop(0);\n   }" : "function SET_RETICLE_VISIBLE(params)\n   {\n      var _loc2_ = params[0];\n      this.CONTENT._visible = _loc2_;\n      this.hitmarker.gotoAndStop(0);\n      this.reticleMC.hitmarkerMC.gotoAndStop(0);\n   }");
		}
		s = s.Substring(0, num3) + text4 + s.Substring(num6 + 1);
		if (spec.Permanent)
		{
			s = ForceVisibleTrueIn(s, "function READY(id)");
			s = ForceVisibleTrueIn(s, "function LOAD_RETICLE()");
			s = ForceVisibleTrueIn(s, "function HUD_RETICLE()");
			s = ForceVisibleTrueIn(s, "function RESET_RETICLE()");
			s = ForceVisibleTrueIn(s, "function RESET_RETICLE_EXTERNAL()");
			s = ForceVisibleTrueIn(s, "function REMOVE()");
		}
		else
		{
			s = SetVisibleFalseIn(s, "function READY(id)");
			s = SetVisibleFalseIn(s, "function LOAD_RETICLE()");
			s = StripForcedVisibleIn(s, "function HUD_RETICLE()");
			s = StripForcedVisibleIn(s, "function RESET_RETICLE()");
			s = StripForcedVisibleIn(s, "function RESET_RETICLE_EXTERNAL()");
			s = StripForcedVisibleIn(s, "function REMOVE()");
		}
		List<string> list = new List<string>();
		if (weaponSpecs != null)
		{
			foreach (KeyValuePair<string, ReticleBuildSpec> weaponSpec in weaponSpecs)
			{
				if (WeaponGroupIds.TryGetValue(weaponSpec.Key, out string value2) && !string.IsNullOrWhiteSpace(weaponSpec.Value.ColorMain) && !string.Equals(weaponSpec.Value.ColorMain, spec.ColorMain, StringComparison.OrdinalIgnoreCase))
				{
					var (value3, value4, value5) = ParseHex(weaponSpec.Value.ColorMain, (r: item, g: item2, b: item3));
					list.Add($"      this.MG_GROUP_COLOURS[\"{value2}\"] = [{value3},{value4},{value5},{alpha}];");
				}
			}
		}
		int num7 = s.IndexOf("function MG_APPLY_GROUP_COLOUR()", StringComparison.Ordinal);
		if (num7 >= 0)
		{
			var (num8, num9) = FindFnBody(s, "function MG_APPLY_GROUP_COLOUR()");
			if (num8 > 0)
			{
				s = s.Substring(0, num7) + s.Substring(num9 + 1);
			}
		}
		s = new Regex("\\r?\\n\\s*this\\.MG_APPLY_GROUP_COLOUR\\(\\);").Replace(s, "");
		s = new Regex("\\r?\\n\\s*this\\.MG_GROUP_COLOURS = \\{\\};(\\r?\\n\\s*this\\.MG_GROUP_COLOURS\\[\"-?\\d+\"\\] = \\[[^\\]]*\\];)*").Replace(s, "");
		s = new Regex("\\r?\\n\\s*this\\.MG_BASE_COLOUR = \\[[^\\]]*\\];").Replace(s, "");
		string text5 = "function MG_APPLY_GROUP_COLOUR()\n   {\n      var _mgc = this.MG_GROUP_COLOURS[String(this.weaponID)];\n      if(_mgc == undefined)\n      {\n         _mgc = this.MG_BASE_COLOUR;\n      }\n      if(_mgc != undefined)\n      {\n         this.DEFAULT_COLOUR = _mgc;\n         if(typeof this.reticleMC.reticle == \"movieclip\")\n         {\n            com.rockstargames.ui.utils.Colour.Colourise(this.reticleMC.reticle,_mgc[0],_mgc[1],_mgc[2],_mgc[3]);\n         }\n      }\n   }\n   ";
		int num10 = s.IndexOf("function SET_RETICLE_TYPE(params)", StringComparison.Ordinal);
		if (num10 < 0)
		{
			if (list.Count == 0)
			{
				return null;
			}
			return Loc.T("error.setReticleTypeNotFound");
		}
		s = s.Substring(0, num10) + text5 + s.Substring(num10);
		string table = $"\n      this.MG_BASE_COLOUR = [{main},{alpha}];" + "\n      this.MG_GROUP_COLOURS = {};" + ((list.Count > 0) ? ("\n" + string.Join("\n", list)) : "");
		Regex regex2 = new Regex(Regex.Escape($"this.DEFAULT_COLOUR = [{main},{alpha}];"));
		s = regex2.Replace(s, (Match m) => m.Value + table, 1);
		var (num11, num12) = FindFnBody(s, "function SET_RETICLE_TYPE(params)");
		if (num11 < 0)
		{
			if (list.Count == 0)
			{
				return null;
			}
			return Loc.T("error.setReticleTypeBodyNotFound");
		}
		string input = s.Substring(num11, num12 - num11 + 1);
		Match match2 = new Regex("this\\.reticleMC\\.gotoAndStop\\([^)]*\\);").Match(input);
		if (!match2.Success)
		{
			if (list.Count == 0)
			{
				return null;
			}
			return Loc.T("error.weaponFrameSwitchNotFound");
		}
		int num13 = num11 + match2.Index + match2.Length;
		s = s.Substring(0, num13) + "\n      this.MG_APPLY_GROUP_COLOUR();" + s.Substring(num13);
		var (num14, num15) = FindFnBody(s, "function SET_RETICLE_LOCKON_TYPE(params)");
		if (num14 >= 0)
		{
			string text6 = s.Substring(num14, num15 - num14 + 1);
			string text7 = new Regex("com\\.rockstargames\\.ui\\.utils\\.Colour\\.Colourise\\(this\\.reticleMC\\.reticle,255,255,255,\\d+\\);").Replace(text6, (Match m) => m.Value + "\n            this.MG_APPLY_GROUP_COLOUR();");
			if ((object)text7 != text6)
			{
				s = s.Substring(0, num14) + text7 + s.Substring(num15 + 1);
			}
		}
		return null;
	}

	internal static string ApplyReloadLook(string s, ReticleBuildSpec spec, string main, int alpha)
	{
		string text = ReticleReloadLook.Normalize(spec.ReloadLook);
		int value = (int)Math.Round((double)alpha * 0.5);
		(int start, int end) tuple = FindFnBody(s, "function HUD_RETICLE()");
		int item = tuple.start;
		int item2 = tuple.end;
		Match match = Regex.Match(s, "this\\.STYLES = \\[([^\\]]*)\\];");
		if (item >= 0 && match.Success && match.Index > item && match.Index < item2)
		{
			string[] array = (from p in match.Groups[1].Value.Split(',')
				select p.Trim()).ToArray();
			string text2 = s.Substring(item, item2 - item + 1);
			int[] array2 = new int[2] { 2, 3 };
			foreach (int num2 in array2)
			{
				if (array.Length <= num2)
				{
					continue;
				}
				string v = array[num2];
				if (Regex.IsMatch(v, "^_loc\\d+_$") && array.Count((string p) => p == v) == 1)
				{
					string text3;
					if (text == "game")
					{
						text3 = VanillaDimStyles[num2];
					}
					else
					{
						text3 = ((!(text == "dim")) ? $"{main},{alpha}" : $"{main},{value}");
					}
					string value2 = text3;
					text2 = new Regex("(var\\s+" + Regex.Escape(v) + "\\s*=\\s*\\[)\\s*-?\\d+\\s*,\\s*-?\\d+\\s*,\\s*-?\\d+\\s*,\\s*-?\\d+\\s*(\\];)").Replace(text2, (Match m) => m.Groups[1].Value + value2 + m.Groups[2].Value, 1);
				}
			}
			s = s.Substring(0, item) + text2 + s.Substring(item2 + 1);
		}
		var (num3, num4) = FindFnBody(s, "function SET_RETICLE_STYLE(params)");
		if (num3 >= 0)
		{
			int length = s.LastIndexOf("function SET_RETICLE_STYLE(params)", num3, StringComparison.Ordinal);
			string text4 = ((text == "game") ? "_mgs == 0" : "_mgs == 0 || _mgs == 2 || _mgs == 3");
			string text5 = "function SET_RETICLE_STYLE(params)\n   {\n      var _mgs = params[0];\n      if(this.reticleMC.reticle == undefined)\n      {\n         return false;\n      }\n      var _mgv = this.STYLES[_mgs];\n      if(_mgv == undefined)\n      {\n         return true;\n      }\n      if(" + text4 + ")\n      {\n         var _mgg = this.MG_GROUP_COLOURS[String(this.weaponID)];\n         if(_mgg != undefined)\n         {\n            _mgv = [_mgg[0],_mgg[1],_mgg[2],_mgv[3]];\n         }\n      }\n      com.rockstargames.ui.utils.Colour.Colourise(this.reticleMC.reticle,_mgv[0],_mgv[1],_mgv[2],_mgv[3]);\n      return true;\n   }";
			s = s.Substring(0, length) + text5 + s.Substring(num4 + 1);
		}
		var (num5, num6) = FindFnBody(s, "function START_DIM_RETICLE(params)");
		if (num5 >= 0)
		{
			string input = s.Substring(num5, num6 - num5 + 1);
			string text6 = ((text == "keep") ? "this.DEFAULT_COLOUR[3]" : "params[0]");
			string text7 = new Regex("this\\.reticleMC\\.reticle\\._alpha = [^;\\r\\n]+;").Replace(input, "this.reticleMC.reticle._alpha = " + text6 + ";");
			s = s.Substring(0, num5) + text7 + s.Substring(num6 + 1);
		}
		return s;
	}

	private static string SetVisibleFalseIn(string s, string fnSignature)
	{
		var (num, num2) = FindFnBody(s, fnSignature);
		if (num < 0)
		{
			return s;
		}
		string text = s.Substring(num, num2 - num + 1).Replace("this.CONTENT._visible = true;", "this.CONTENT._visible = false;");
		return s.Substring(0, num) + text + s.Substring(num2 + 1);
	}

	private static string StripForcedVisibleIn(string s, string fnSignature)
	{
		var (num, num2) = FindFnBody(s, fnSignature);
		if (num < 0)
		{
			return s;
		}
		string text = Regex.Replace(s.Substring(num, num2 - num + 1), "[ \\t]*this\\.CONTENT\\._visible = true;\\r?\\n?", "");
		return s.Substring(0, num) + text + s.Substring(num2 + 1);
	}

	private static (int start, int end) FindFnBody(string s, string fnSignature)
	{
		int num = s.IndexOf(fnSignature, StringComparison.Ordinal);
		if (num < 0)
		{
			return (start: -1, end: -1);
		}
		int num2 = s.IndexOf('{', num);
		if (num2 < 0)
		{
			return (start: -1, end: -1);
		}
		int num3 = 0;
		int i;
		for (i = num2; i < s.Length; i++)
		{
			if (s[i] == '{')
			{
				num3++;
			}
			else if (s[i] == '}')
			{
				num3--;
				if (num3 == 0)
				{
					break;
				}
			}
		}
		if (num3 != 0)
		{
			return (start: -1, end: -1);
		}
		return (start: num2, end: i);
	}

	private static string ForceVisibleTrueIn(string s, string fnSignature)
	{
		int num = s.IndexOf(fnSignature, StringComparison.Ordinal);
		if (num < 0)
		{
			return s;
		}
		int num2 = s.IndexOf('{', num);
		if (num2 < 0)
		{
			return s;
		}
		int num3 = 0;
		int i;
		for (i = num2; i < s.Length; i++)
		{
			if (s[i] == '{')
			{
				num3++;
			}
			else if (s[i] == '}')
			{
				num3--;
				if (num3 == 0)
				{
					break;
				}
			}
		}
		if (num3 != 0)
		{
			return s;
		}
		string text = s.Substring(num2, i - num2 + 1);
		string text2 = (text.Contains("this.CONTENT._visible") ? text.Replace("this.CONTENT._visible = false;", "this.CONTENT._visible = true;") : (text.Substring(0, text.Length - 1) + "   this.CONTENT._visible = true;\n   }"));
		return s.Substring(0, num2) + text2 + s.Substring(i + 1);
	}

	private static (int r, int g, int b) ParseHex(string? hex, (int r, int g, int b) fallback)
	{
		if (string.IsNullOrWhiteSpace(hex))
		{
			return fallback;
		}
		string text = hex.TrimStart('#');
		if (text.Length != 6)
		{
			return fallback;
		}
		try
		{
			return (r: Convert.ToInt32(text.Substring(0, 2), 16), g: Convert.ToInt32(text.Substring(2, 2), 16), b: Convert.ToInt32(text.Substring(4, 2), 16));
		}
		catch
		{
			return fallback;
		}
	}

	private static void SwapGfxHeader(string filePath, bool toSwf)
	{
		if (!File.Exists(filePath))
		{
			return;
		}
		byte[] array = new byte[3];
		using FileStream fileStream = new FileStream(filePath, FileMode.Open, FileAccess.ReadWrite);
		if (fileStream.Length < 3)
		{
			return;
		}
		fileStream.Read(array, 0, 3);
		if (toSwf)
		{
			if (array[0] == 67 && array[1] == 70 && array[2] == 88)
			{
				fileStream.Position = 1L;
				fileStream.WriteByte(87);
				fileStream.WriteByte(83);
			}
			else if (array[0] == 71 && array[1] == 70 && array[2] == 88)
			{
				fileStream.Position = 0L;
				fileStream.WriteByte(70);
				fileStream.WriteByte(87);
				fileStream.WriteByte(83);
			}
		}
		else if (array[0] == 67 && array[1] == 87 && array[2] == 83)
		{
			fileStream.Position = 1L;
			fileStream.WriteByte(70);
			fileStream.WriteByte(88);
		}
		else if (array[0] == 70 && array[1] == 87 && array[2] == 83)
		{
			fileStream.Position = 0L;
			fileStream.WriteByte(71);
			fileStream.WriteByte(70);
			fileStream.WriteByte(88);
		}
	}

	private string ToolError(ToolRun run, string javaExe, string key)
	{
		if (run.ExitCode != 0)
		{
			ToolFailed = true;
		}
		List<string> list = run.Output.Where((string l) => l.Contains("Error", StringComparison.OrdinalIgnoreCase) || l.Contains("Exception", StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
		if (list.Count == 0)
		{
			list = run.Output.TakeLast(2).ToList();
		}
		string text = string.Join(" | ", list);
		if (text.Length > 300)
		{
			text = text.Substring(0, 300) + "...";
		}
		string text2 = run.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "timeout";
		FeatureLog.Write("прицел", $"{key}: java={javaExe} exit={text2}\n  " + ((run.Output.Count == 0) ? "(no output)" : string.Join("\n  ", run.Output)));
		return Loc.T(key) + " [java " + text2 + ((text.Length > 0) ? (": " + text) : "") + "]";
	}

	private static string Q(string path)
	{
		return "\"" + AnsiPath.ForArg(path) + "\"";
	}

	private static ToolRun RunProcess(string fileName, string arguments)
	{
		List<string> output = new List<string>();
		using (Process process = new Process
		{
			StartInfo = new ProcessStartInfo
			{
				FileName = AnsiPath.ForExe(fileName),
				Arguments = arguments,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			}
		})
		{
			JavaLaunch.Apply(process.StartInfo);
			process.OutputDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				if (!string.IsNullOrWhiteSpace(e.Data))
				{
					Console.WriteLine("   [ReticleTool] " + e.Data);
					Keep(e.Data);
				}
			};
			process.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				if (!string.IsNullOrWhiteSpace(e.Data))
				{
					Console.WriteLine("   [ReticleTool Err] " + e.Data);
					Keep(e.Data);
				}
			};
			process.Start();
			JavaLaunch.Started(process.StartInfo, process, "/_/MiamiGraphics.Core/Services/ReticleBuilderService.cs", "RunProcess");
			try
			{
				process.PriorityClass = ProcessPriorityClass.BelowNormal;
			}
			catch
			{
			}
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			if (!process.WaitForExit(180000))
			{
				Console.WriteLine("[ReticleBuilder] tool timed out after 180s - killing.");
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				lock (output)
				{
					return new ToolRun(null, output.ToList());
				}
			}
			process.WaitForExit();
			lock (output)
			{
				return new ToolRun(process.ExitCode, output.ToList());
			}
		}
		void Keep(string line)
		{
			lock (output)
			{
				output.Add((line.Length > 500) ? line.Substring(0, 500) : line);
				if (output.Count > 20)
				{
					output.RemoveAt(0);
				}
			}
		}
	}
}
