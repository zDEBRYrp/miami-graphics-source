using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Xml;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using MiamiGraphics.Core.Services.Armor;
using MiamiGraphics.Core.Services.Vegetation.Dlc;

namespace MiamiGraphics.Core.Services.Sky;

public static class SkyObjects
{
	public readonly record struct Vertex(Vector3 P, Vector3 N, byte R, byte G, byte B, byte A, float U, float V);

	public sealed record Mesh(Vector3 Origin, IReadOnlyList<Vertex> Vertices, IReadOnlyList<int> Indices)
	{
		public Vector3 Min => new Vector3(Vertices.Min((Vertex v) => v.P.X), Vertices.Min((Vertex v) => v.P.Y), Vertices.Min((Vertex v) => v.P.Z));

		public Vector3 Max => new Vector3(Vertices.Max((Vertex v) => v.P.X), Vertices.Max((Vertex v) => v.P.Y), Vertices.Max((Vertex v) => v.P.Z));
	}

	private sealed record Placed(string Model, Mesh Mesh, uint Hours);

	public const string ArchiveFile = "miami_sky.rpf";

	public const string YtypName = "miami_sky.ytyp";

	public const string YmapName = "miami_sky.ymap";

	public const string RainbowModel = "mg_sky_rainbow";

	public const string CometModel = "mg_sky_comet";

	public static readonly Vector3 Viewer = new Vector3(-150f, -650f, 65f);

	public const float RainbowDistance = 2600f;

	public const float RainbowDepressionDeg = 17f;

	public const float RainbowRadiusDeg = 42f;

	public const float RainbowWidthDeg = 2.4f;

	public const float RainbowGroundZ = -40f;

	public const int RainbowSegments = 96;

	public const float RainbowEmissive = 3.5f;

	public const float CometDistance = 6000f;

	public const float CometElevationDeg = 32f;

	public const float CometTailLength = 1400f;

	public const float CometHeadWidth = 160f;

	public const float CometTailTiltDeg = 35f;

	public const int CometSegments = 12;

	public const float CometEmissive = 6f;

	public const int RainbowTexW = 128;

	public const int RainbowTexH = 4;

	public const int CometTexW = 128;

	public const int CometTexH = 32;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public const float LodDist = 12000f;

	private static float Rad(double deg)
	{
		return (float)(deg * Math.PI / 180.0);
	}

	public static Vector2 Heading(double azimuthDeg)
	{
		return new Vector2(MathF.Sin(Rad(azimuthDeg)), MathF.Cos(Rad(azimuthDeg)));
	}

	public static Mesh Rainbow(double azimuthDeg)
	{
		Vector2 vector = Heading(azimuthDeg);
		Vector3 vector2 = new Vector3(vector.X, vector.Y, 0f);
		Vector3 vector3 = new Vector3(vector.Y, 0f - vector.X, 0f);
		float num = 2600f;
		Vector3 origin = new Vector3(Viewer.X + vector2.X * num, Viewer.Y + vector2.Y * num, Viewer.Z - num * MathF.Tan(Rad(17.0)));
		float num2 = num * MathF.Tan(Rad(42.0));
		float num3 = num * MathF.Tan(Rad(2.4000000953674316));
		float num4 = num2 - num3 / 2f;
		float num5 = num2 + num3 / 2f;
		float num6 = MathF.Asin(Math.Clamp((-40f - origin.Z) / num5, -1f, 1f));
		float num7 = (float)Math.PI - num6;
		Vector3 n = -vector2;
		List<Vertex> list = new List<Vertex>();
		List<int> list2 = new List<int>();
		for (int i = 0; i <= 96; i++)
		{
			float num8 = (float)i / 96f;
			float x = num6 + (num7 - num6) * num8;
			Vector3 vector4 = vector3 * MathF.Cos(x) + Vector3.UnitZ * MathF.Sin(x);
			list.Add(new Vertex(vector4 * num4, n, byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue, 0f, num8));
			list.Add(new Vertex(vector4 * num5, n, byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue, 1f, num8));
			if (i != 0)
			{
				int num9 = list.Count - 4;
				list2.AddRange(new int[6]
				{
					num9,
					num9 + 1,
					num9 + 2,
					num9 + 2,
					num9 + 1,
					num9 + 3
				});
			}
		}
		return new Mesh(origin, list, list2);
	}

	public static Mesh Comet(double azimuthDeg, double tail)
	{
		Vector2 vector = Heading(azimuthDeg);
		float x = Rad(32.0);
		Vector3 vector2 = Vector3.Normalize(new Vector3(vector.X * MathF.Cos(x), vector.Y * MathF.Cos(x), MathF.Sin(x)));
		Vector3 origin = Viewer + vector2 * 6000f;
		Vector3 vector3 = Vector3.Normalize(new Vector3(vector.Y, 0f - vector.X, 0f));
		Vector3 vector4 = Vector3.Normalize(Vector3.Cross(vector3, vector2));
		float x2 = Rad(35.0);
		Vector3 vector5 = Vector3.Normalize(vector4 * MathF.Cos(x2) + vector3 * MathF.Sin(x2));
		Vector3 vector6 = Vector3.Normalize(Vector3.Cross(vector2, vector5));
		float num = 1400f * (float)Math.Clamp(tail, 0.5, 2.0);
		Vector3 n = -vector2;
		List<Vertex> list = new List<Vertex>();
		List<int> list2 = new List<int>();
		float num2 = 80f;
		for (int i = 0; i <= 12; i++)
		{
			float num3 = (float)i / 12f;
			float num4 = 0f - num2 + (num + num2) * num3;
			float num5 = 80f * (1f + 1.6f * num3);
			Vector3 vector7 = vector5 * num4;
			list.Add(new Vertex(vector7 - vector6 * num5, n, byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue, num3, 0f));
			list.Add(new Vertex(vector7 + vector6 * num5, n, byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue, num3, 1f));
			if (i != 0)
			{
				int num6 = list.Count - 4;
				list2.AddRange(new int[6]
				{
					num6,
					num6 + 1,
					num6 + 2,
					num6 + 2,
					num6 + 1,
					num6 + 3
				});
			}
		}
		return new Mesh(origin, list, list2);
	}

	private static (double R, double G, double B) Hsv(double hDeg, double s, double v)
	{
		double num = (hDeg % 360.0 + 360.0) % 360.0 / 60.0;
		double num2 = v * s;
		double num3 = num2 * (1.0 - Math.Abs(num % 2.0 - 1.0));
		double num4 = v - num2;
		var (num5, num6, num7) = ((num < 1.0) ? (num2, num3, 0.0) : ((num < 2.0) ? (num3, num2, 0.0) : ((num < 3.0) ? (0.0, num2, num3) : ((num < 4.0) ? (0.0, num3, num2) : ((!(num < 5.0)) ? (num2, 0.0, num3) : (num3, 0.0, num2))))));
		return (R: num5 + num4, G: num6 + num4, B: num7 + num4);
	}

	public static (double R, double G, double B, double A) RainbowColour(double u)
	{
		u = Math.Clamp(u, 0.0, 1.0);
		(double R, double G, double B) tuple = Hsv(275.0 * (1.0 - u), 0.78, 1.0);
		double item = tuple.R;
		double item2 = tuple.G;
		double item3 = tuple.B;
		double item4 = Math.Pow(Math.Sin(Math.PI * u), 0.7) * 0.55;
		return (R: item, G: item2, B: item3, A: item4);
	}

	public static byte[] RainbowTexture()
	{
		byte[] array = new byte[2048];
		for (int i = 0; i < 128; i++)
		{
			(double R, double G, double B, double A) tuple = RainbowColour(((double)i + 0.5) / 128.0);
			double item = tuple.R;
			double item2 = tuple.G;
			double item3 = tuple.B;
			double item4 = tuple.A;
			for (int j = 0; j < 4; j++)
			{
				Put(array, (j * 128 + i) * 4, item, item2, item3, item4);
			}
		}
		return array;
	}

	public static (double Core, double Glow) CometShape(double u, double v, double tail)
	{
		double num = (v - 0.5) * 2.0;
		double num2 = CometHeadU(tail);
		double num3 = (u - num2) / 0.035;
		double item = Math.Exp(0.0 - (num3 * num3 + num * num * 9.0));
		double num4 = Math.Max(0.0, u - num2) / (1.0 - num2);
		double num5 = 0.25 + 0.75 * num4;
		double item2 = Math.Exp((0.0 - num) * num / (num5 * num5) * 2.2) * Math.Exp((0.0 - num4) * 2.6) * Math.Clamp((u - num2 + 0.06) / 0.06, 0.0, 1.0);
		return (Core: item, Glow: item2);
	}

	public static double CometHeadU(double tail)
	{
		double num = 1400.0 * Math.Clamp(tail, 0.5, 2.0);
		return 80.0 / (80.0 + num);
	}

	public static byte[] CometTexture(string hex, double tail)
	{
		double[] array = SkyEditorOps.TintMul(hex);
		byte[] array2 = new byte[16384];
		for (int i = 0; i < 32; i++)
		{
			for (int j = 0; j < 128; j++)
			{
				(double Core, double Glow) tuple = CometShape(((double)j + 0.5) / 128.0, ((double)i + 0.5) / 32.0, tail);
				double item = tuple.Core;
				double item2 = tuple.Glow;
				double num = Math.Clamp(item + item2 * 0.7, 0.0, 1.0);
				double num2 = ((num > 0.0001) ? (item / (item + item2 * 0.7)) : 0.0);
				Put(array2, (i * 128 + j) * 4, num2 + (1.0 - num2) * array[0], num2 + (1.0 - num2) * array[1], num2 + (1.0 - num2) * array[2], num);
			}
		}
		return array2;
	}

	private static void Put(byte[] px, int i, double r, double g, double b, double a)
	{
		px[i] = B(b);
		px[i + 1] = B(g);
		px[i + 2] = B(r);
		px[i + 3] = B(a);
		static byte B(double v)
		{
			return (byte)Math.Round(Math.Clamp(v, 0.0, 1.0) * 255.0);
		}
	}

	private static string F(float v)
	{
		return v.ToString("0.######", Inv);
	}

	private static string V3(Vector3 v)
	{
		return $"x=\"{F(v.X)}\" y=\"{F(v.Y)}\" z=\"{F(v.Z)}\"";
	}

	public static byte[] BuildYdr(string name, Mesh mesh, byte[] bgra, int w, int h, float emissive)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_sky_ydr_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			Texture texture = PedTextureEncoder.Encode(bgra, w, h, name, PedTextureFormat.Bc3);
			File.WriteAllBytes(Path.Combine(text, name + ".dds"), DDSIO.GetDDSFile(texture));
			Vector3 min = mesh.Min;
			Vector3 max = mesh.Max;
			Vector3 v = (min + max) / 2f;
			float v2 = (max - min).Length() / 2f;
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Drawable>\n");
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder3 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(15, 1, stringBuilder2);
			handler.AppendLiteral(" <Name>");
			handler.AppendFormatted(name);
			handler.AppendLiteral("</Name>\n");
			stringBuilder3.Append(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(62, 2, stringBuilder2);
			handler.AppendLiteral(" <BoundingSphereCenter ");
			handler.AppendFormatted(V3(v));
			handler.AppendLiteral(" />\n <BoundingSphereRadius value=\"");
			handler.AppendFormatted(F(v2));
			handler.AppendLiteral("\" />\n");
			stringBuilder4.Append(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(42, 2, stringBuilder2);
			handler.AppendLiteral(" <BoundingBoxMin ");
			handler.AppendFormatted(V3(min));
			handler.AppendLiteral(" />\n <BoundingBoxMax ");
			handler.AppendFormatted(V3(max));
			handler.AppendLiteral(" />\n");
			stringBuilder5.Append(ref handler);
			stringBuilder.Append(" <LodDistHigh value=\"9998\" />\n <LodDistMed value=\"9998\" />\n <LodDistLow value=\"9998\" />\n <LodDistVlow value=\"9998\" />\n");
			stringBuilder.Append(" <FlagsHigh value=\"1\" />\n <FlagsMed value=\"0\" />\n <FlagsLow value=\"0\" />\n <FlagsVlow value=\"0\" />\n");
			stringBuilder.Append(" <ShaderGroup>\n  <TextureDictionary>\n   <Item>\n");
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder6 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(106, 1, stringBuilder2);
			handler.AppendLiteral("    <Name>");
			handler.AppendFormatted(name);
			handler.AppendLiteral("</Name>\n    <Unk32 value=\"128\" />\n    <Usage>DEFAULT</Usage>\n    <UsageFlags>UNK24</UsageFlags>\n");
			stringBuilder6.Append(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder7 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(76, 2, stringBuilder2);
			handler.AppendLiteral("    <ExtraFlags value=\"0\" />\n    <Width value=\"");
			handler.AppendFormatted(texture.Width);
			handler.AppendLiteral("\" />\n    <Height value=\"");
			handler.AppendFormatted(texture.Height);
			handler.AppendLiteral("\" />\n");
			stringBuilder7.Append(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder8 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(90, 2, stringBuilder2);
			handler.AppendLiteral("    <MipLevels value=\"");
			handler.AppendFormatted(texture.Levels);
			handler.AppendLiteral("\" />\n    <Format>D3DFMT_DXT5</Format>\n    <FileName>");
			handler.AppendFormatted(name);
			handler.AppendLiteral(".dds</FileName>\n");
			stringBuilder8.Append(ref handler);
			stringBuilder.Append("   </Item>\n  </TextureDictionary>\n  <Shaders>\n   <Item>\n");
			stringBuilder.Append("    <Name>emissive</Name>\n    <FileName>emissive_alpha.sps</FileName>\n    <RenderBucket value=\"1\" />\n    <Parameters>\n");
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder9 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(82, 1, stringBuilder2);
			handler.AppendLiteral("     <Item name=\"DiffuseSampler\" type=\"Texture\">\n      <Name>");
			handler.AppendFormatted(name);
			handler.AppendLiteral("</Name>\n     </Item>\n");
			stringBuilder9.Append(ref handler);
			stringBuilder.Append("     <Item name=\"matMaterialColorScale\" type=\"Vector\" x=\"1\" y=\"0\" z=\"0\" w=\"1\" />\n");
			stringBuilder.Append("     <Item name=\"HardAlphaBlend\" type=\"Vector\" x=\"1\" y=\"0\" z=\"0\" w=\"0\" />\n");
			stringBuilder.Append("     <Item name=\"useTessellation\" type=\"Vector\" x=\"0\" y=\"0\" z=\"0\" w=\"0\" />\n");
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder10 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(77, 1, stringBuilder2);
			handler.AppendLiteral("     <Item name=\"emissiveMultiplier\" type=\"Vector\" x=\"");
			handler.AppendFormatted(F(emissive));
			handler.AppendLiteral("\" y=\"0\" z=\"0\" w=\"0\" />\n");
			stringBuilder10.Append(ref handler);
			stringBuilder.Append("     <Item name=\"globalAnimUV1\" type=\"Vector\" x=\"0\" y=\"1\" z=\"0\" w=\"0\" />\n");
			stringBuilder.Append("     <Item name=\"globalAnimUV0\" type=\"Vector\" x=\"1\" y=\"0\" z=\"0\" w=\"0\" />\n");
			stringBuilder.Append("    </Parameters>\n   </Item>\n  </Shaders>\n </ShaderGroup>\n");
			stringBuilder.Append(" <DrawableModelsHigh>\n  <Item>\n   <RenderMask value=\"255\" />\n   <Flags value=\"0\" />\n   <HasSkin value=\"0\" />\n");
			stringBuilder.Append("   <BoneIndex value=\"0\" />\n   <Unknown1 value=\"0\" />\n   <Geometries>\n    <Item>\n     <ShaderIndex value=\"0\" />\n");
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder11 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(62, 2, stringBuilder2);
			handler.AppendLiteral("     <BoundingBoxMin ");
			handler.AppendFormatted(V3(min));
			handler.AppendLiteral(" w=\"0\" />\n     <BoundingBoxMax ");
			handler.AppendFormatted(V3(max));
			handler.AppendLiteral(" w=\"0\" />\n");
			stringBuilder11.Append(ref handler);
			stringBuilder.Append("     <VertexBuffer>\n      <Flags value=\"0\" />\n      <Layout type=\"GTAV1\">\n       <Position />\n       <Normal />\n       <Colour0 />\n       <TexCoord0 />\n      </Layout>\n      <Data>\n");
			foreach (Vertex vertex in mesh.Vertices)
			{
				stringBuilder2 = stringBuilder.Append("       ");
				StringBuilder stringBuilder12 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(17, 12, stringBuilder2);
				handler.AppendFormatted(F(vertex.P.X));
				handler.AppendLiteral(" ");
				handler.AppendFormatted(F(vertex.P.Y));
				handler.AppendLiteral(" ");
				handler.AppendFormatted(F(vertex.P.Z));
				handler.AppendLiteral("   ");
				handler.AppendFormatted(F(vertex.N.X));
				handler.AppendLiteral(" ");
				handler.AppendFormatted(F(vertex.N.Y));
				handler.AppendLiteral(" ");
				handler.AppendFormatted(F(vertex.N.Z));
				handler.AppendLiteral("   ");
				handler.AppendFormatted(vertex.R);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(vertex.G);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(vertex.B);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(vertex.A);
				handler.AppendLiteral("   ");
				handler.AppendFormatted(F(vertex.U));
				handler.AppendLiteral(" ");
				handler.AppendFormatted(F(vertex.V));
				stringBuilder12.Append(ref handler).Append('\n');
			}
			stringBuilder.Append("      </Data>\n     </VertexBuffer>\n     <IndexBuffer>\n      <Data>\n       ");
			stringBuilder.Append(string.Join(" ", mesh.Indices));
			stringBuilder.Append("\n      </Data>\n     </IndexBuffer>\n    </Item>\n   </Geometries>\n  </Item>\n </DrawableModelsHigh>\n</Drawable>\n");
			return (XmlYdr.GetYdr(stringBuilder.ToString(), text) ?? throw new InvalidDataException(name + ": ydr import failed")).Save();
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

	public static uint TimeFlags(IEnumerable<int> hours)
	{
		return hours.Where((int h) => h >= 0 && h < 24).Aggregate(0u, (uint f, int h) => f | (uint)(1 << h));
	}

	private static string Ytyp(IReadOnlyList<Placed> items)
	{
		StringBuilder stringBuilder = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<CMapTypes>\n <extensions />\n <archetypes>\n");
		foreach (Placed item in items)
		{
			Vector3 min = item.Mesh.Min;
			Vector3 max = item.Mesh.Max;
			Vector3 v = (min + max) / 2f;
			stringBuilder.Append("  <Item type=\"CTimeArchetypeDef\">\n");
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder3 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(81, 1, stringBuilder2);
			handler.AppendLiteral("   <lodDist value=\"");
			handler.AppendFormatted(F(12000f));
			handler.AppendLiteral("\" />\n   <flags value=\"0\" />\n   <specialAttribute value=\"0\" />\n");
			stringBuilder3.Append(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(70, 4, stringBuilder2);
			handler.AppendLiteral("   <bbMin ");
			handler.AppendFormatted(V3(min));
			handler.AppendLiteral(" />\n   <bbMax ");
			handler.AppendFormatted(V3(max));
			handler.AppendLiteral(" />\n   <bsCentre ");
			handler.AppendFormatted(V3(v));
			handler.AppendLiteral(" />\n   <bsRadius value=\"");
			handler.AppendFormatted(F((max - min).Length() / 2f));
			handler.AppendLiteral("\" />\n");
			stringBuilder4.Append(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(90, 3, stringBuilder2);
			handler.AppendLiteral("   <hdTextureDist value=\"");
			handler.AppendFormatted(F(12000f));
			handler.AppendLiteral("\" />\n   <name>");
			handler.AppendFormatted(item.Model);
			handler.AppendLiteral("</name>\n   <textureDictionary>");
			handler.AppendFormatted(item.Model);
			handler.AppendLiteral("</textureDictionary>\n");
			stringBuilder5.Append(ref handler);
			stringBuilder.Append("   <clipDictionary />\n   <drawableDictionary />\n   <physicsDictionary />\n   <assetType>ASSET_TYPE_DRAWABLE</assetType>\n");
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder6 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(81, 2, stringBuilder2);
			handler.AppendLiteral("   <assetName>");
			handler.AppendFormatted(item.Model);
			handler.AppendLiteral("</assetName>\n   <extensions />\n   <timeFlags value=\"");
			handler.AppendFormatted(item.Hours);
			handler.AppendLiteral("\" />\n  </Item>\n");
			stringBuilder6.Append(ref handler);
		}
		stringBuilder.Append(" </archetypes>\n <name>miami_sky</name>\n <dependencies />\n <compositeEntityTypes />\n</CMapTypes>\n");
		return stringBuilder.ToString();
	}

	private static string Ymap(IReadOnlyList<Placed> items)
	{
		Vector3 vector = new Vector3(float.MaxValue);
		Vector3 vector2 = new Vector3(float.MinValue);
		foreach (Placed item in items)
		{
			vector = Vector3.Min(vector, item.Mesh.Origin + item.Mesh.Min);
			vector2 = Vector3.Max(vector2, item.Mesh.Origin + item.Mesh.Max);
		}
		Vector3 v = vector - new Vector3(12000f, 12000f, 12000f);
		Vector3 v2 = vector2 + new Vector3(12000f, 12000f, 12000f);
		StringBuilder stringBuilder = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<CMapData>\n <name>miami_sky</name>\n <parent />\n");
		stringBuilder.Append(" <flags value=\"0\" />\n <contentFlags value=\"1\" />\n");
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(52, 2, stringBuilder2);
		handler.AppendLiteral(" <streamingExtentsMin ");
		handler.AppendFormatted(V3(v));
		handler.AppendLiteral(" />\n <streamingExtentsMax ");
		handler.AppendFormatted(V3(v2));
		handler.AppendLiteral(" />\n");
		stringBuilder3.Append(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(62, 2, stringBuilder2);
		handler.AppendLiteral(" <entitiesExtentsMin ");
		handler.AppendFormatted(V3(vector));
		handler.AppendLiteral(" />\n <entitiesExtentsMax ");
		handler.AppendFormatted(V3(vector2));
		handler.AppendLiteral(" />\n <entities>\n");
		stringBuilder4.Append(ref handler);
		foreach (Placed item2 in items)
		{
			stringBuilder.Append("  <Item type=\"CEntityDef\">\n");
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(86, 1, stringBuilder2);
			handler.AppendLiteral("   <archetypeName>");
			handler.AppendFormatted(item2.Model);
			handler.AppendLiteral("</archetypeName>\n   <flags value=\"1572864\" />\n   <guid value=\"0\" />\n");
			stringBuilder5.Append(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder6 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(57, 1, stringBuilder2);
			handler.AppendLiteral("   <position ");
			handler.AppendFormatted(V3(item2.Mesh.Origin));
			handler.AppendLiteral(" />\n   <rotation x=\"0\" y=\"0\" z=\"0\" w=\"1\" />\n");
			stringBuilder6.Append(ref handler);
			stringBuilder.Append("   <scaleXY value=\"1\" />\n   <scaleZ value=\"1\" />\n   <parentIndex value=\"-1\" />\n");
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder7 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(102, 1, stringBuilder2);
			handler.AppendLiteral("   <lodDist value=\"");
			handler.AppendFormatted(F(12000f));
			handler.AppendLiteral("\" />\n   <childLodDist value=\"0\" />\n   <lodLevel>LODTYPES_DEPTH_ORPHANHD</lodLevel>\n");
			stringBuilder7.Append(ref handler);
			stringBuilder.Append("   <numChildren value=\"0\" />\n   <priorityLevel>PRI_REQUIRED</priorityLevel>\n   <extensions />\n");
			stringBuilder.Append("   <ambientOcclusionMultiplier value=\"255\" />\n   <artificialAmbientOcclusion value=\"255\" />\n   <tintValue value=\"0\" />\n  </Item>\n");
		}
		stringBuilder.Append(" </entities>\n <containerLods />\n <boxOccluders />\n <occludeModels />\n <physicsDictionaries />\n");
		stringBuilder.Append(" <instancedData>\n  <ImapLink />\n  <PropInstanceList />\n  <GrassInstanceList />\n </instancedData>\n");
		stringBuilder.Append(" <timeCycleModifiers />\n <carGenerators />\n</CMapData>\n");
		return stringBuilder.ToString();
	}

	private static byte[] Meta(string xml)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_sky_meta_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(xml);
			return XmlMeta.GetData(xmlDocument, MetaFormat.RSC, text) ?? throw new InvalidDataException("meta import failed");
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

	public static Dictionary<string, byte[]> Files(SkyEditorSettings s)
	{
		s = SkyEditorSettings.Normalize(s);
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		List<Placed> list = new List<Placed>();
		if (s.Rainbow.On)
		{
			Mesh mesh = Rainbow(s.Rainbow.Azimuth);
			dictionary["mg_sky_rainbow.ydr"] = BuildYdr("mg_sky_rainbow", mesh, RainbowTexture(), 128, 4, 3.5f * (float)s.Rainbow.Brightness);
			list.Add(new Placed("mg_sky_rainbow", mesh, TimeFlags(s.Rainbow.VisibleHours())));
		}
		if (s.Comet.On)
		{
			Mesh mesh2 = Comet(s.Comet.Azimuth, s.Comet.Tail);
			dictionary["mg_sky_comet.ydr"] = BuildYdr("mg_sky_comet", mesh2, CometTexture(s.Comet.Colour ?? "#bfe3ff", s.Comet.Tail), 128, 32, 6f * (float)s.Comet.Brightness);
			list.Add(new Placed("mg_sky_comet", mesh2, TimeFlags(SkyCometSettings.NightHours)));
		}
		if (list.Count == 0)
		{
			return dictionary;
		}
		JenkIndex.Ensure("miami_sky");
		foreach (Placed item in list)
		{
			JenkIndex.Ensure(item.Model);
		}
		dictionary["miami_sky.ytyp"] = Meta(Ytyp(list));
		dictionary["miami_sky.ymap"] = Meta(Ymap(list));
		return dictionary;
	}

	public static byte[] OpenArchive(IReadOnlyDictionary<string, byte[]> files)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_sky_" + Guid.NewGuid().ToString("N") + ".rpf");
		try
		{
			Rpf7Writer.Write(text, (from f in files.OrderBy((KeyValuePair<string, byte[]> f) => f.Key, StringComparer.OrdinalIgnoreCase)
				select Rpf7Entry.FromBytes(f.Key, f.Value)).ToList());
			return File.ReadAllBytes(text);
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
	}
}
