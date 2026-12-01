using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ImageMagick;
using MiamiGraphics.Core.Services.Vegetation.Formats;
using MiamiGraphics.Core.Services.Vegetation.Index;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public static class VegetationSheets
{
	public const int MaxItems = 96;

	public const int MinSize = 64;

	public const int MaxSize = 1024;

	public const int SheetVersion = 1;

	private static readonly Regex SafeName = new Regex("^[a-z0-9_+.-]{1,128}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly string[] Extensions = new string[4] { ".ytd", ".ydr", ".ydd", ".yft" };

	public static bool IsSafe(string? name)
	{
		if (name != null && SafeName.IsMatch(name.ToLowerInvariant()))
		{
			return !name.Contains("..");
		}
		return false;
	}

	private static string FileOf(string ytd)
	{
		string n = ytd.Trim().ToLowerInvariant();
		if (!Extensions.Any((string e) => n.EndsWith(e, StringComparison.Ordinal)))
		{
			return n + ".ytd";
		}
		return n;
	}

	public static string SheetFileName(string identity, string file, string texture, int size)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{identity}\n{file.ToLowerInvariant()}\n{texture.ToLowerInvariant()}\n{size}\nv{1}"))).ToLowerInvariant().Substring(0, 32) + ".webp";
	}

	public static async Task<Dictionary<string, string?>> ExtractAsync(IReadOnlyList<VegSheetRequest> items, int size, VegetationGameIndex index, string outDir, IReadOnlyDictionary<string, string>? parents = null, CancellationToken ct = default(CancellationToken))
	{
		if (items.Count > 96)
		{
			throw new ArgumentException($"Листов за вызов не больше {96}.", "items");
		}
		size = Math.Clamp(size, 64, 1024);
		Directory.CreateDirectory(outDir);
		ConcurrentDictionary<string, string?> result = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
		Dictionary<string, List<VegSheetRequest>> dictionary = new Dictionary<string, List<VegSheetRequest>>(StringComparer.OrdinalIgnoreCase);
		foreach (VegSheetRequest item3 in items)
		{
			result[item3.Key] = null;
			if (IsSafe(item3.Ytd) && IsSafe(item3.Texture))
			{
				string key = FileOf(item3.Ytd);
				if (!dictionary.TryGetValue(key, out var value))
				{
					value = (dictionary[key] = new List<VegSheetRequest>());
				}
				value.Add(item3);
			}
		}
		await Parallel.ForEachAsync(dictionary, new ParallelOptions
		{
			MaxDegreeOfParallelism = 4,
			CancellationToken = ct
		}, async (KeyValuePair<string, List<VegSheetRequest>> g, CancellationToken token) =>
		{
			await Task.Yield();
			List<VegSheetRequest> list2 = new List<VegSheetRequest>();
			VegSource vegSource = index.Find(g.Key);
			if (vegSource != null)
			{
				string identity = vegSource.Identity;
				foreach (VegSheetRequest item4 in g.Value)
				{
					string text = Path.Combine(outDir, SheetFileName(identity, g.Key, item4.Texture, size));
					if (File.Exists(text))
					{
						result[item4.Key] = text;
					}
					else
					{
						list2.Add(item4);
					}
				}
				if (list2.Count != 0)
				{
					Dictionary<string, ResourceTextures> cache = new Dictionary<string, ResourceTextures>(StringComparer.OrdinalIgnoreCase);
					foreach (VegSheetRequest item5 in list2)
					{
						token.ThrowIfCancellationRequested();
						try
						{
							(VegSource, string, ResourceTextures, TexRef)? tuple = Find(index, g.Key, item5.Texture, parents, cache, token);
							if (tuple.HasValue)
							{
								(VegSource, string, ResourceTextures, TexRef) value2 = tuple.Value;
								ResourceTextures item = value2.Item3;
								TexRef item2 = value2.Item4;
								string text2 = Path.Combine(outDir, SheetFileName(identity, g.Key, item5.Texture, size));
								if (!File.Exists(text2))
								{
									var (rgba, w, h) = DecodeFor(item, item2, size);
									WriteWebp(rgba, w, h, size, text2, 88);
								}
								result[item5.Key] = text2;
							}
						}
						catch (OperationCanceledException)
						{
							throw;
						}
						catch
						{
						}
					}
				}
			}
		});
		return new Dictionary<string, string>(result, StringComparer.Ordinal);
	}

	private static (VegSource Src, string File, ResourceTextures Rt, TexRef Tex)? Find(VegetationGameIndex index, string file, string texture, IReadOnlyDictionary<string, string>? parents, Dictionary<string, ResourceTextures?> cache, CancellationToken ct)
	{
		string text = file;
		for (int i = 0; i < 8; i++)
		{
			if (text == null)
			{
				break;
			}
			VegSource vegSource = index.Find(text);
			if (vegSource != null)
			{
				if (!cache.TryGetValue(text, out ResourceTextures value))
				{
					try
					{
						value = ResourceTextures.Open(index.Read(vegSource, ct), text);
					}
					catch (OperationCanceledException)
					{
						throw;
					}
					catch
					{
						value = null;
					}
					cache[text] = value;
				}
				TexRef texRef = value?.FindAll(texture).FirstOrDefault((TexRef t) => TextureCodec.CanDecode(t.Format));
				if (value != null && texRef != null)
				{
					return (vegSource, text, value, texRef);
				}
			}
			if (parents == null || !text.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
			{
				break;
			}
			string text2 = text;
			string key = text2.Substring(0, text2.Length - 4);
			text = (parents.TryGetValue(key, out string value2) ? (value2 + ".ytd") : null);
		}
		return null;
	}

	internal static (byte[] Rgba, int W, int H) DecodeFor(ResourceTextures rt, TexRef tex, int size)
	{
		int level = 0;
		for (int num = tex.Spans.Count - 1; num >= 0; num--)
		{
			LevelSpan levelSpan = tex.Spans[num];
			if (Math.Max(levelSpan.Width, levelSpan.Height) >= size)
			{
				level = num;
				break;
			}
		}
		return DecodeLevel(rt, tex, level);
	}

	internal static (byte[] Rgba, int W, int H) DecodeLevel(ResourceTextures rt, TexRef tex, int level)
	{
		LevelSpan levelSpan = tex.Spans[Math.Clamp(level, 0, tex.Spans.Count - 1)];
		ReadOnlySpan<byte> readOnlySpan = rt.Payload(tex);
		return (Rgba: TextureCodec.Decode(tex.Format, readOnlySpan.Slice(levelSpan.Offset, levelSpan.Bytes), levelSpan.Width, levelSpan.Height), W: levelSpan.Width, H: levelSpan.Height);
	}

	internal static (int W, int H) WriteWebp(byte[] rgba, int w, int h, int max, string path, int quality = 82, int? exactW = null, int? exactH = null)
	{
		using MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(rgba, new PixelReadSettings((uint)w, (uint)h, StorageType.Char, PixelMapping.RGBA));
		if (exactW.HasValue)
		{
			int valueOrDefault = exactW.GetValueOrDefault();
			if (exactH.HasValue)
			{
				int valueOrDefault2 = exactH.GetValueOrDefault();
				if (valueOrDefault != w || valueOrDefault2 != h)
				{
					magickImage.Resize(new MagickGeometry((uint)valueOrDefault, (uint)valueOrDefault2)
					{
						IgnoreAspectRatio = true
					});
					goto IL_0072;
				}
			}
		}
		if (w > max || h > max)
		{
			magickImage.Resize(new MagickGeometry((uint)max, (uint)max)
			{
				IgnoreAspectRatio = false
			});
		}
		goto IL_0072;
		IL_0072:
		magickImage.Quality = (uint)quality;
		magickImage.Settings.SetDefine(MagickFormat.WebP, "alpha-quality", "95");
		magickImage.Settings.SetDefine(MagickFormat.WebP, "exact", "true");
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string text = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
		magickImage.Write(text, MagickFormat.WebP);
		File.Move(text, path, overwrite: true);
		return (W: (int)magickImage.Width, H: (int)magickImage.Height);
	}
}
