using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using CodeWalker;
using CodeWalker.GameFiles;
using CodeWalker.Utils;

namespace MiamiGraphics.Core.Services.Billboards;

public static class BillboardFarSplit
{
	public const int Side = 64;

	public static string TextureName(BbBoard b)
	{
		return "mgbb_" + JenkHash.GenHash(b.Id.ToLowerInvariant()).ToString("x8");
	}

	public static (int W, int H) Size(BbBoard b)
	{
		double num = BillboardInventory.Aspect(b);
		if (!(num >= 1.0))
		{
			return (W: Pow(64.0 * num), H: 64);
		}
		return (W: 64, H: Pow(64.0 / num));
		static int Pow(double v)
		{
			return (int)Math.Clamp(Math.Pow(2.0, Math.Round(Math.Log2(Math.Max(1.0, v)))), 8.0, 64.0);
		}
	}

	public static byte[] Apply(byte[] src, string fileName, IReadOnlyList<BbPlanQuad> quads, Func<BbPlanQuad, BbRgba?> picture, List<string> problems)
	{
		bool flag = fileName.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase);
		string text = Path.Combine(Path.GetTempPath(), "mg_bb_split_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			XmlDocument xmlDocument = new XmlDocument();
			YddFile yddFile = null;
			if (flag)
			{
				yddFile = new YddFile();
				yddFile.Load(src);
				xmlDocument.LoadXml(YddXml.GetXml(yddFile, text));
			}
			else
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(src);
				xmlDocument.LoadXml(YdrXml.GetXml(ydrFile, text));
			}
			XmlElement xmlElement = xmlDocument.DocumentElement ?? throw new InvalidDataException("пустая модель");
			if (yddFile != null)
			{
				KeepOwnEmbedded(xmlElement, yddFile, text);
			}
			CultureInfo inv = CultureInfo.InvariantCulture;
			int num = 0;
			foreach (BbPlanQuad quad in quads)
			{
				BbQuad q = quad.Quad;
				string text2 = $"{fileName}: {quad.Board.Id} L{q.Level}";
				XmlElement xmlElement2 = (flag ? xmlElement.SelectNodes("Item").Cast<XmlElement>().FirstOrDefault((XmlElement it) =>
				{
					string text3 = it.SelectSingleNode("Name")?.InnerText;
					return text3 != null && text3.Length > 0 && XmlMeta.GetHash(text3).Hash == q.Model;
				}) : xmlElement);
				if (xmlElement2 == null)
				{
					problems.Add($"{text2}: нет модели {q.Model:x8}");
					continue;
				}
				XmlElement xmlElement3 = null;
				string[] array = new string[4] { "DrawableModelsHigh", "DrawableModelsMedium", "DrawableModelsLow", "DrawableModelsVeryLow" };
				string[] array2 = ((q.Uvs == null) ? array : new string[1] { array[Math.Clamp(q.Lod, 0, 3)] });
				foreach (string xpath in array2)
				{
					if (xmlElement2.SelectSingleNode(xpath) is XmlElement xmlElement4 && xmlElement4.SelectNodes("Item").Count > 0)
					{
						xmlElement3 = xmlElement4;
						break;
					}
				}
				if (xmlElement3 == null || !(xmlElement2.SelectSingleNode("ShaderGroup") is XmlElement xmlElement5) || !(xmlElement5.SelectSingleNode("Shaders") is XmlElement xmlElement6))
				{
					problems.Add(text2 + ": нет геометрий");
					continue;
				}
				List<XmlElement> list = (from XmlElement g in xmlElement3.SelectNodes("Item/Geometries/Item")
					where g.GetAttribute("mgbb") != "1"
					select g).ToList();
				if (q.Geo < 0 || q.Geo >= list.Count)
				{
					problems.Add($"{text2}: нет геометрии {q.Geo}");
					continue;
				}
				XmlElement xmlElement7 = list[q.Geo];
				List<XmlElement> list2 = xmlElement6.SelectNodes("Item").Cast<XmlElement>().ToList();
				if (!(xmlElement7.SelectSingleNode("IndexBuffer/Data") is XmlElement xmlElement8) || !(xmlElement7.SelectSingleNode("VertexBuffer/Data") is XmlElement xmlElement9) || !int.TryParse((xmlElement7.SelectSingleNode("ShaderIndex") as XmlElement)?.GetAttribute("value"), NumberStyles.Integer, inv, out var result) || result < 0 || result >= list2.Count)
				{
					problems.Add($"{text2}: геометрия {q.Geo} без буферов");
					continue;
				}
				XmlNode? xmlNode = xmlElement7.SelectSingleNode("VertexBuffer/Layout");
				int num3 = (((xmlNode != null) ? (from e in xmlNode.ChildNodes.OfType<XmlElement>()
					select e.Name).ToList() : null) ?? new List<string>()).IndexOf("TexCoord0");
				if (num3 < 0)
				{
					problems.Add(text2 + ": нет развёртки");
					continue;
				}
				if (q.Uvs != null)
				{
					if (Rewrap(xmlElement7, xmlElement8, xmlElement9, num3, quad, text2, problems))
					{
						num++;
					}
					continue;
				}
				XmlElement xmlElement10 = (XmlElement)list2[result].CloneNode(deep: true);
				string texName = TextureName(quad.Board);
				int num4 = 0;
				foreach (XmlElement item in xmlElement10.SelectNodes("Parameters/Item[@type='Texture']/Name").Cast<XmlElement>().ToList())
				{
					if (string.Equals(item.InnerText.Trim(), q.Tex, StringComparison.OrdinalIgnoreCase))
					{
						item.InnerText = texName;
						num4++;
					}
				}
				if (num4 == 0)
				{
					problems.Add(text2 + ": шейдер геометрии без " + q.Tex);
					continue;
				}
				List<string> list3 = (from x in xmlElement9.InnerText.Split('\n')
					select x.Trim() into x
					where x.Length > 0
					select x).ToList();
				List<int> list4 = (from x in xmlElement8.InnerText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
					select int.Parse(x, inv)).ToList();
				HashSet<(int, int, int)> hashSet = q.Tris.Select((int[] t) => Key(t[0], t[1], t[2])).ToHashSet();
				List<int> list5 = new List<int>(list4.Count);
				List<int> list6 = new List<int>();
				List<string> list7 = new List<string>();
				Dictionary<int, int> dictionary = new Dictionary<int, int>();
				for (int num5 = 0; num5 + 2 < list4.Count; num5 += 3)
				{
					if (!hashSet.Contains(Key(list4[num5], list4[num5 + 1], list4[num5 + 2])) || list4[num5] >= list3.Count || list4[num5 + 1] >= list3.Count || list4[num5 + 2] >= list3.Count)
					{
						list5.Add(list4[num5]);
						list5.Add(list4[num5 + 1]);
						list5.Add(list4[num5 + 2]);
						continue;
					}
					for (int num6 = 0; num6 < 3; num6++)
					{
						int num7 = list4[num5 + num6];
						if (!dictionary.TryGetValue(num7, out var value))
						{
							string[] array3 = list3[num7].Split("   ");
							if (num3 < array3.Length)
							{
								string[] array4 = array3[num3].Split(' ', StringSplitOptions.RemoveEmptyEntries);
								if (array4 != null && array4.Length >= 2 && float.TryParse(array4[0], NumberStyles.Float, inv, out var result2) && float.TryParse(array4[1], NumberStyles.Float, inv, out var result3))
								{
									array3[num3] = FloatUtil.ToString((float)((double)result2 * q.Uv[0] + q.Uv[1])) + " " + FloatUtil.ToString((float)((double)result3 * q.Uv[2] + q.Uv[3]));
								}
							}
							value = (dictionary[num7] = list7.Count);
							list7.Add(string.Join("   ", array3));
						}
						list6.Add(value);
					}
				}
				if (list6.Count != q.Tris.Count * 3)
				{
					problems.Add($"{text2}: треугольников квада {list6.Count / 3} из {q.Tris.Count}");
					continue;
				}
				BbRgba bbRgba = picture(quad);
				if (bbRgba == null)
				{
					problems.Add(text2 + ": нет картинки");
					continue;
				}
				xmlElement8.InnerText = ((list5.Count > 0) ? string.Join(" ", list5.Select((int x) => x.ToString(inv))) : "0 0 0");
				xmlElement6.AppendChild(xmlElement10);
				int num8 = xmlElement6.SelectNodes("Item").Count - 1;
				XmlElement xmlElement11 = (XmlElement)xmlElement7.CloneNode(deep: true);
				xmlElement11.SetAttribute("mgbb", "1");
				((XmlElement)xmlElement11.SelectSingleNode("ShaderIndex")).SetAttribute("value", num8.ToString(inv));
				((XmlElement)xmlElement11.SelectSingleNode("IndexBuffer/Data")).InnerText = string.Join(" ", list6.Select((int x) => x.ToString(inv)));
				((XmlElement)xmlElement11.SelectSingleNode("VertexBuffer/Data")).InnerText = "\n" + string.Join("\n", list7) + "\n";
				xmlElement7.ParentNode.InsertAfter(xmlElement11, xmlElement7);
				XmlElement xmlElement12 = xmlElement5.SelectSingleNode("TextureDictionary") as XmlElement;
				if (xmlElement12 == null)
				{
					xmlElement12 = xmlDocument.CreateElement("TextureDictionary");
					xmlElement5.PrependChild(xmlElement12);
				}
				foreach (XmlElement item2 in (from XmlElement it in xmlElement12.SelectNodes("Item")
					where string.Equals(it.SelectSingleNode("Name")?.InnerText, texName, StringComparison.OrdinalIgnoreCase)
					select it).ToList())
				{
					xmlElement12.RemoveChild(item2);
				}
				StringBuilder stringBuilder = new StringBuilder();
				BuildTexture(texName, bbRgba).WriteXml(stringBuilder, 0, text);
				XmlElement xmlElement13 = xmlDocument.CreateElement("Item");
				xmlElement13.InnerXml = stringBuilder.ToString();
				xmlElement12.AppendChild(xmlElement13);
				num++;
			}
			if (num == 0)
			{
				return src;
			}
			foreach (XmlElement item3 in xmlElement.SelectNodes("//*[@mgbb]").Cast<XmlElement>())
			{
				item3.RemoveAttribute("mgbb");
			}
			byte[] data = XmlMeta.GetData(xmlDocument, flag ? MetaFormat.Ydd : MetaFormat.Ydr, text);
			if (data == null || data.Length <= 0)
			{
				throw new InvalidOperationException(fileName + ": модель не собралась");
			}
			return data;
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

	private static bool Rewrap(XmlElement g, XmlElement idata, XmlElement vdata, int tc, BbPlanQuad pq, string where, List<string> problems)
	{
		BbQuad quad = pq.Quad;
		CultureInfo inv = CultureInfo.InvariantCulture;
		List<string> list = (from x in vdata.InnerText.Split('\n')
			select x.Trim() into x
			where x.Length > 0
			select x).ToList();
		List<int> list2 = (from x in idata.InnerText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
			select int.Parse(x, inv)).ToList();
		Dictionary<(int, int, int), (int[], double[])> dictionary = new Dictionary<(int, int, int), (int[], double[])>();
		for (int num = 0; num < quad.Tris.Count; num++)
		{
			dictionary[Key(quad.Tris[num][0], quad.Tris[num][1], quad.Tris[num][2])] = (quad.Tris[num], quad.Uvs[num]);
		}
		List<int> list3 = new List<int>(list2.Count);
		List<int> list4 = new List<int>();
		List<string> list5 = new List<string>();
		Dictionary<(int, long, long), int> dictionary2 = new Dictionary<(int, long, long), int>();
		for (int num2 = 0; num2 + 2 < list2.Count; num2 += 3)
		{
			if (list2[num2] >= list.Count || list2[num2 + 1] >= list.Count || list2[num2 + 2] >= list.Count || !dictionary.TryGetValue(Key(list2[num2], list2[num2 + 1], list2[num2 + 2]), out var value))
			{
				list3.Add(list2[num2]);
				list3.Add(list2[num2 + 1]);
				list3.Add(list2[num2 + 2]);
				continue;
			}
			for (int num3 = 0; num3 < 3; num3++)
			{
				int num4 = list2[num2 + num3];
				int num5 = Array.IndexOf(value.Item1, num4);
				double num6 = value.Item2[num5 * 2];
				double num7 = value.Item2[num5 * 2 + 1];
				(int, long, long) key = (num4, (long)Math.Round(num6 * 100000.0), (long)Math.Round(num7 * 100000.0));
				if (!dictionary2.TryGetValue(key, out var value2))
				{
					string[] array = list[num4].Split("   ");
					if (tc >= array.Length)
					{
						problems.Add($"{where}: вершина {num4} без развёртки");
						return false;
					}
					array[tc] = FloatUtil.ToString((float)num6) + " " + FloatUtil.ToString((float)num7);
					value2 = (dictionary2[key] = list5.Count);
					list5.Add(string.Join("   ", array));
				}
				list4.Add(value2);
			}
		}
		if (list4.Count != quad.Tris.Count * 3)
		{
			problems.Add($"{where}: треугольников лица {list4.Count / 3} из {quad.Tris.Count}");
			return false;
		}
		idata.InnerText = ((list3.Count > 0) ? string.Join(" ", list3.Select((int x) => x.ToString(inv))) : "0 0 0");
		XmlElement xmlElement = (XmlElement)g.CloneNode(deep: true);
		xmlElement.SetAttribute("mgbb", "1");
		((XmlElement)xmlElement.SelectSingleNode("IndexBuffer/Data")).InnerText = string.Join(" ", list4.Select((int x) => x.ToString(inv)));
		((XmlElement)xmlElement.SelectSingleNode("VertexBuffer/Data")).InnerText = "\n" + string.Join("\n", list5) + "\n";
		g.ParentNode.InsertAfter(xmlElement, g);
		return true;
	}

	private static (int, int, int) Key(int a, int b, int c)
	{
		if (a <= b && a <= c)
		{
			return (a, b, c);
		}
		if (b <= a && b <= c)
		{
			return (b, c, a);
		}
		return (c, a, b);
	}

	private static void KeepOwnEmbedded(XmlElement root, YddFile ydd, string tmp)
	{
		foreach (XmlElement item in root.SelectNodes("Item"))
		{
			string text = item.SelectSingleNode("Name")?.InnerText;
			if (string.IsNullOrEmpty(text))
			{
				continue;
			}
			uint hash = XmlMeta.GetHash(text).Hash;
			if (ydd.Dict == null || !ydd.Dict.TryGetValue(hash, out var value))
			{
				continue;
			}
			foreach (XmlElement item2 in item.SelectNodes("ShaderGroup/TextureDictionary/Item").Cast<XmlElement>().ToList())
			{
				string tn = item2.SelectSingleNode("Name")?.InnerText;
				Texture texture = value.ShaderGroup?.TextureDictionary?.Textures?.data_items?.FirstOrDefault((Texture x) => string.Equals(x?.Name, tn, StringComparison.OrdinalIgnoreCase));
				if (texture != null && item2.SelectSingleNode("FileName") is XmlElement xmlElement2)
				{
					string text2 = $"mg_{hash:x8}_{texture.Name}.dds";
					File.WriteAllBytes(Path.Combine(tmp, text2), DDSIO.GetDDSFile(texture));
					xmlElement2.InnerText = text2;
				}
			}
		}
	}

	internal static Texture BuildTexture(string name, BbRgba pic)
	{
		int width = pic.Width;
		int height = pic.Height;
		List<byte[]> list = new List<byte[]>();
		byte[] array = new byte[width * height * 4];
		for (int i = 0; i < width * height; i++)
		{
			array[i * 4] = pic.Data[i * 4 + 2];
			array[i * 4 + 1] = pic.Data[i * 4 + 1];
			array[i * 4 + 2] = pic.Data[i * 4];
			array[i * 4 + 3] = byte.MaxValue;
		}
		list.Add(array);
		int num = width;
		int num2 = height;
		while (num > 4 && num2 > 4)
		{
			int num3 = num / 2;
			int num4 = num2 / 2;
			byte[] array2 = new byte[num3 * num4 * 4];
			for (int j = 0; j < num4; j++)
			{
				for (int k = 0; k < num3; k++)
				{
					for (int l = 0; l < 4; l++)
					{
						array2[(j * num3 + k) * 4 + l] = (byte)((array[(2 * j * num + 2 * k) * 4 + l] + array[(2 * j * num + 2 * k + 1) * 4 + l] + array[((2 * j + 1) * num + 2 * k) * 4 + l] + array[((2 * j + 1) * num + 2 * k + 1) * 4 + l] + 2) / 4);
					}
				}
			}
			list.Add(array2);
			array = array2;
			num = num3;
			num2 = num4;
		}
		return new Texture
		{
			Name = name,
			NameHash = JenkHash.GenHash(name.ToLowerInvariant()),
			Width = (ushort)width,
			Height = (ushort)height,
			Depth = 1,
			Levels = (byte)list.Count,
			Format = TextureFormat.D3DFMT_A8R8G8B8,
			Stride = (ushort)(width * 4),
			Data = new TextureData
			{
				FullData = list.SelectMany((byte[] result) => result).ToArray()
			},
			VFT = 0u,
			Unknown_4h = 1u,
			Unknown_30h = 1,
			Unknown_32h = 0,
			UsageData = 538269056u
		};
	}
}
