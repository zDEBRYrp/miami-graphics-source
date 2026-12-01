using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.Parser;
using RageLib.GTA5.ResourceWrappers.PC.Particles;
using RageLib.Helpers;
using RageLib.ResourceWrappers;

namespace MiamiGraphics.Core.Services;

public static class TracerComponentTextures
{
	public sealed class TextureMeta
	{
		public string Name { get; set; } = "";

		public int Width { get; set; }

		public int Height { get; set; }

		public int MipMapLevels { get; set; }

		public int Stride { get; set; }

		public uint Format { get; set; }

		public bool HasDds { get; set; }

		public long RawLen { get; set; }
	}

	public sealed class DumpedTexture
	{
		public string Name { get; init; } = "";

		public string? DdsPath { get; init; }

		public int Width { get; init; }

		public int Height { get; init; }

		public int MipMapLevels { get; init; }

		public int Stride { get; init; }

		public TextureFormat Format { get; init; }

		public byte[] RawData { get; init; } = Array.Empty<byte>();
	}

	public const string ComponentKey = "tracers";

	public const string DumpDirName = "dds";

	public const string MetaFileName = "tracers_textures.json";

	private const string MainTextureName = "ptfx_bullet_tracer";

	private const string HeatTextureName = "ptfx_bullet_tacer_heat";

	private const string RgTextureName = "ptfx_bullet_tracer_rg";

	private const string BloodTextureName = "ptfx_blood_spray";

	private static readonly string[] CanonicalTextureNames = new string[4] { "ptfx_bullet_tracer", "ptfx_bullet_tacer_heat", "ptfx_bullet_tracer_rg", "ptfx_blood_spray" };

	private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true,
		WriteIndented = true
	};

	public static void DumpForComponent(string workDir, ResolvedComponentMap componentMap, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string s) =>
			{
				Console.WriteLine(s);
			};
		}
		if (componentMap?.Components == null || !componentMap.Components.TryGetValue("tracers", out ComponentInfo value) || value == null || !value.IsFound || value.InternalPaths == null || value.InternalPaths.Count == 0)
		{
			return;
		}
		string text = Path.Combine(workDir, "components", "tracers");
		if (!Directory.Exists(text))
		{
			log("[TracerDump] components/tracers нет на диске - skip");
			return;
		}
		string text2 = ResolveCoreYpt(text, value);
		if (text2 == null)
		{
			log("[TracerDump] core.ypt не найден в " + text + " - skip");
		}
		else
		{
			DumpFromYpt(text2, text, log);
		}
	}

	public static void DumpFromYpt(string coreYptPath, string componentDir, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string s) =>
			{
				Console.WriteLine(s);
			};
		}
		ParticlesFileWrapper_GTA5_pc particlesFileWrapper_GTA5_pc = new ParticlesFileWrapper_GTA5_pc();
		particlesFileWrapper_GTA5_pc.Load(coreYptPath);
		ITextureList textureList = particlesFileWrapper_GTA5_pc.Particles?.TextureDictionary?.Textures;
		if (textureList == null || textureList.Count == 0)
		{
			log("[TracerDump] WARNING: пустой TextureDictionary в " + coreYptPath + " - дамп пропущен");
			return;
		}
		List<ITexture> list = new List<ITexture>();
		foreach (ITexture item in textureList)
		{
			list.Add(item);
		}
		string text = Path.Combine(componentDir, "dds");
		Directory.CreateDirectory(text);
		List<TextureMeta> list2 = new List<TextureMeta>();
		string[] canonicalTextureNames = CanonicalTextureNames;
		foreach (string name in canonicalTextureNames)
		{
			ITexture texture = list.FirstOrDefault((ITexture t) => t.Name != null && t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
			if (texture == null)
			{
				log("[TracerDump] info: '" + name + "' нет в core.ypt - skip");
				continue;
			}
			byte[] textureData;
			try
			{
				textureData = texture.GetTextureData();
			}
			catch (Exception ex)
			{
				log($"[TracerDump] WARNING: '{name}' GetTextureData упал ({ex.GetType().Name}) - skip");
				continue;
			}
			File.WriteAllBytes(Path.Combine(text, name + ".raw"), textureData);
			bool flag = false;
			if (IsTextureDataSane(texture))
			{
				try
				{
					DDSIO.SaveTextureData(texture, Path.Combine(text, name + ".dds"));
					flag = true;
				}
				catch (Exception ex2)
				{
					log($"[TracerDump] WARNING: '{name}' SaveTextureData упал ({ex2.GetType().Name}) - только raw");
				}
			}
			else
			{
				log($"[TracerDump] WARNING: '{name}' мип-чейн битый ({textureData.LongLength} б) - только raw");
			}
			list2.Add(new TextureMeta
			{
				Name = name,
				Width = texture.Width,
				Height = texture.Height,
				MipMapLevels = texture.MipMapLevels,
				Stride = texture.Stride,
				Format = (uint)texture.Format,
				HasDds = flag,
				RawLen = textureData.LongLength
			});
			log($"[TracerDump] '{name}' → raw{(flag ? "+dds" : "")} (W={texture.Width} H={texture.Height} {texture.Format} mips={texture.MipMapLevels})");
		}
		File.WriteAllText(Path.Combine(componentDir, "tracers_textures.json"), JsonSerializer.Serialize(list2, JsonOpts));
		if (!list2.Any((TextureMeta m) => m.Name.Equals("ptfx_bullet_tracer", StringComparison.OrdinalIgnoreCase)))
		{
			log("[TracerDump] WARNING: 'ptfx_bullet_tracer' не извлечена - кросс-инжект с этого редукса будет недоступен");
			return;
		}
		log($"[TracerDump] OK: извлечено текстур {list2.Count}, meta → {"tracers_textures.json"}");
	}

	public static List<DumpedTexture>? TryReadDumped(string componentDir, Action<string>? log = null)
	{
		if (log == null)
		{
			log = (string s) =>
			{
				Console.WriteLine(s);
			};
		}
		string path = Path.Combine(componentDir, "tracers_textures.json");
		string text = Path.Combine(componentDir, "dds");
		if (!File.Exists(path) || !Directory.Exists(text))
		{
			return null;
		}
		List<TextureMeta> list;
		try
		{
			list = JsonSerializer.Deserialize<List<TextureMeta>>(File.ReadAllText(path), JsonOpts);
		}
		catch (Exception ex)
		{
			log($"[TracerDump] WARNING: {"tracers_textures.json"} не читается ({ex.GetType().Name}) - fallback на live-извлечение");
			return null;
		}
		if (list == null || list.Count == 0)
		{
			return null;
		}
		List<DumpedTexture> list2 = new List<DumpedTexture>();
		foreach (TextureMeta item in list)
		{
			string path2 = Path.Combine(text, item.Name + ".raw");
			if (!File.Exists(path2))
			{
				log("[TracerDump] WARNING: нет " + item.Name + ".raw в дампе - skip");
				continue;
			}
			byte[] rawData = File.ReadAllBytes(path2);
			string ddsPath = null;
			if (item.HasDds)
			{
				string text2 = Path.Combine(text, item.Name + ".dds");
				if (File.Exists(text2))
				{
					ddsPath = text2;
				}
			}
			list2.Add(new DumpedTexture
			{
				Name = item.Name,
				DdsPath = ddsPath,
				Width = item.Width,
				Height = item.Height,
				MipMapLevels = item.MipMapLevels,
				Stride = item.Stride,
				Format = (TextureFormat)item.Format,
				RawData = rawData
			});
		}
		if (list2.Count <= 0)
		{
			return null;
		}
		return list2;
	}

	private static string? ResolveCoreYpt(string componentDir, ComponentInfo info)
	{
		foreach (string internalPath in info.InternalPaths)
		{
			if (internalPath.EndsWith(".ypt", StringComparison.OrdinalIgnoreCase))
			{
				string text = Path.Combine(componentDir, RpfDiffEngine.DiskSafePath(internalPath).Replace('/', Path.DirectorySeparatorChar));
				if (File.Exists(text))
				{
					return text;
				}
			}
		}
		return Directory.EnumerateFiles(componentDir, "*.ypt", SearchOption.AllDirectories).FirstOrDefault();
	}

	private static bool IsTextureDataSane(ITexture tex)
	{
		long num = 0L;
		int num2 = tex.Width;
		int num3 = tex.Height;
		for (int i = 0; i < tex.MipMapLevels; i++)
		{
			long num4;
			switch (tex.Format)
			{
			case TextureFormat.D3DFMT_DXT1:
				num4 = (long)(Math.Max(1, (num2 + 3) / 4) * Math.Max(1, (num3 + 3) / 4)) * 8L;
				break;
			case TextureFormat.D3DFMT_BC7:
			case TextureFormat.D3DFMT_ATI2:
			case TextureFormat.D3DFMT_DXT3:
			case TextureFormat.D3DFMT_DXT5:
				num4 = (long)(Math.Max(1, (num2 + 3) / 4) * Math.Max(1, (num3 + 3) / 4)) * 16L;
				break;
			case TextureFormat.D3DFMT_ATI1:
				num4 = (long)(Math.Max(1, (num2 + 3) / 4) * Math.Max(1, (num3 + 3) / 4)) * 8L;
				break;
			case TextureFormat.D3DFMT_A8R8G8B8:
				num4 = (long)num2 * (long)num3 * 4;
				break;
			case TextureFormat.D3DFMT_A8:
			case TextureFormat.D3DFMT_L8:
				num4 = (long)num2 * (long)num3;
				break;
			default:
				num4 = -1L;
				break;
			}
			long num5 = num4;
			if (num5 < 0)
			{
				return true;
			}
			num += num5;
			num2 = Math.Max(1, num2 / 2);
			num3 = Math.Max(1, num3 / 2);
		}
		try
		{
			return tex.GetTextureData().LongLength == num;
		}
		catch
		{
			return false;
		}
	}
}
