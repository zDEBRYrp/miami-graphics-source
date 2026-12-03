using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public class MinimapLayoutService
{
	public const string FrontendXmlTargetPath = "common/data/ui/frontend.xml";

	private static readonly string[] DefaultTargetPaths = new string[1] { "common/data/ui/frontend.xml" };

	public static readonly IReadOnlyList<MinimapLayoutElement> VanillaElements = new MinimapLayoutElement[3]
	{
		new MinimapLayoutElement("minimap", -0.0045m, 0.002m, 0.150m, 0.188888m),
		new MinimapLayoutElement("minimap_mask", 0.020m, 0.032m, 0.111m, 0.159m),
		new MinimapLayoutElement("minimap_blur", -0.030m, 0.022m, 0.266m, 0.237m)
	};

	public static readonly IReadOnlyList<MinimapLayoutElement> VanillaBigmapElements = new MinimapLayoutElement[3]
	{
		new MinimapLayoutElement("bigmap", -0.003975m, 0.022m, 0.364m, 0.460416666m),
		new MinimapLayoutElement("bigmap_mask", 0.145m, 0.015m, 0.176m, 0.395m),
		new MinimapLayoutElement("bigmap_blur", -0.019m, 0.022m, 0.262m, 0.464m)
	};

	private const decimal MaxSafezone = 0.05m;

	private const decimal MinimapVisibleCenterY = 0.5220588m;

	public const decimal MinScale = 0.70m;

	public const decimal MaxScale = 1.50m;

	public const decimal OffscreenShift = 9999m;

	private const decimal OffscreenFrom = 2m;

	private const decimal CollapsedSize = 0.0006m;

	private static readonly string[] BackgroundElements = new string[2] { "minimap_mask", "minimap_blur" };

	public static List<MinimapLayoutElement> BuildCustomElements(decimal posX, decimal posY)
	{
		MinimapLayoutElement minimapLayoutElement = VanillaElements[0];
		decimal dx = posX - minimapLayoutElement.PosX;
		decimal dy = posY - minimapLayoutElement.PosY;
		return AppendBigmap(VanillaElements.Select((MinimapLayoutElement e) => e with
		{
			PosX = e.PosX + dx,
			PosY = e.PosY + dy
		}).ToList());
	}

	public static List<MinimapLayoutElement> BuildCustomElements(decimal posX, decimal posY, decimal scaleX, decimal scaleY)
	{
		return WithScale(BuildCustomElements(posX, posY), scaleX, scaleY);
	}

	public static decimal ClampScale(decimal? scale)
	{
		if (scale.HasValue)
		{
			decimal valueOrDefault = scale.GetValueOrDefault();
			if (!(valueOrDefault <= 0m))
			{
				valueOrDefault = Math.Round(valueOrDefault, 2, MidpointRounding.AwayFromZero);
				if (!(valueOrDefault < 0.70m))
				{
					if (!(valueOrDefault > 1.50m))
					{
						return valueOrDefault;
					}
					return 1.50m;
				}
				return 0.70m;
			}
		}
		return 1m;
	}

	public static (decimal Fx, decimal Fy) ScaleAnchorFor(string? placement)
	{
		string text = (placement ?? string.Empty).Trim().ToLowerInvariant();
		if (!(text == "center"))
		{
			if (text == "top")
			{
				return (Fx: 0.5m, Fy: 1m);
			}
			return (Fx: 0m, Fy: 0m);
		}
		return (Fx: 0.5m, Fy: 0m);
	}

	private static bool IsMinimapGroup(string element)
	{
		if (!string.Equals(element, "minimap", StringComparison.OrdinalIgnoreCase) && !string.Equals(element, "minimap_mask", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(element, "minimap_blur", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static List<MinimapLayoutElement> WithScale(IReadOnlyList<MinimapLayoutElement> elements, decimal scaleX, decimal scaleY, decimal anchorFx = 0m, decimal anchorFy = 0m)
	{
		List<MinimapLayoutElement> list = elements?.ToList() ?? new List<MinimapLayoutElement>();
		decimal sx = ClampScale(scaleX);
		decimal sy = ClampScale(scaleY);
		if (sx == 1m && sy == 1m)
		{
			return list;
		}
		MinimapLayoutElement minimapLayoutElement = list.FirstOrDefault((MinimapLayoutElement e) => string.Equals(e.Element, "minimap", StringComparison.OrdinalIgnoreCase));
		if ((object)minimapLayoutElement != null)
		{
			decimal? sizeX = minimapLayoutElement.SizeX;
			if (sizeX.HasValue)
			{
				decimal valueOrDefault = sizeX.GetValueOrDefault();
				sizeX = minimapLayoutElement.SizeY;
				if (sizeX.HasValue)
				{
					decimal valueOrDefault2 = sizeX.GetValueOrDefault();
					decimal num = Math.Clamp(anchorFx, 0m, 1m);
					decimal num2 = Math.Clamp(anchorFy, 0m, 1m);
					decimal ax = minimapLayoutElement.PosX + num * valueOrDefault;
					decimal ay = minimapLayoutElement.PosY - num2 * valueOrDefault2;
					return list.Select((MinimapLayoutElement e) =>
					{
						if (IsMinimapGroup(e.Element))
						{
							MinimapLayoutElement minimapLayoutElement2 = e with
							{
								PosX = R(ax + (e.PosX - ax) * sx),
								PosY = R(ay + (e.PosY - ay) * sy)
							};
							decimal? sizeX2 = e.SizeX;
							decimal? sizeX3;
							if (sizeX2.HasValue)
							{
								decimal valueOrDefault3 = sizeX2.GetValueOrDefault();
								sizeX3 = R(valueOrDefault3 * sx);
							}
							else
							{
								sizeX3 = null;
							}
							minimapLayoutElement2 = minimapLayoutElement2 with { SizeX = sizeX3 };
							sizeX2 = e.SizeY;
							decimal? sizeY;
							if (sizeX2.HasValue)
							{
								decimal valueOrDefault4 = sizeX2.GetValueOrDefault();
								sizeY = R(valueOrDefault4 * sy);
							}
							else
							{
								sizeY = null;
							}
							minimapLayoutElement2 = minimapLayoutElement2 with { SizeY = sizeY };
							return minimapLayoutElement2;
						}
						return e;
					}).ToList();
				}
			}
		}
		return list;
		static decimal R(decimal v)
		{
			return Math.Round(v, 6, MidpointRounding.AwayFromZero);
		}
	}

	public static (decimal ScaleX, decimal ScaleY) DetectScale(MinimapLayoutElement? minimap, MinimapLayoutElement? mask)
	{
		MinimapLayoutElement minimapLayoutElement = VanillaElements[0];
		MinimapLayoutElement minimapLayoutElement2 = VanillaElements[1];
		decimal? num = minimap?.SizeX;
		if (num.HasValue)
		{
			decimal valueOrDefault = num.GetValueOrDefault();
			num = minimap.SizeY;
			if (num.HasValue)
			{
				decimal valueOrDefault2 = num.GetValueOrDefault();
				decimal num2 = valueOrDefault / minimapLayoutElement.SizeX.Value;
				decimal num3 = valueOrDefault2 / minimapLayoutElement.SizeY.Value;
				if (Math.Abs(num2 - 1m) < 0.005m && Math.Abs(num3 - 1m) < 0.005m)
				{
					return (ScaleX: 1m, ScaleY: 1m);
				}
				if (num2 < 0.695m || num2 > 1.505m || num3 < 0.695m || num3 > 1.505m)
				{
					return (ScaleX: 1m, ScaleY: 1m);
				}
				num = mask?.SizeX;
				if (num.HasValue)
				{
					decimal valueOrDefault3 = num.GetValueOrDefault();
					num = mask.SizeY;
					if (num.HasValue)
					{
						decimal valueOrDefault4 = num.GetValueOrDefault();
						if (Math.Abs(valueOrDefault3 / minimapLayoutElement2.SizeX.Value - num2) > 0.01m || Math.Abs(valueOrDefault4 / minimapLayoutElement2.SizeY.Value - num3) > 0.01m)
						{
							return (ScaleX: 1m, ScaleY: 1m);
						}
						return (ScaleX: ClampScale(num2), ScaleY: ClampScale(num3));
					}
				}
				return (ScaleX: 1m, ScaleY: 1m);
			}
		}
		return (ScaleX: 1m, ScaleY: 1m);
	}

	public static List<MinimapLayoutElement> AppendBigmap(IReadOnlyList<MinimapLayoutElement> elements)
	{
		List<MinimapLayoutElement> list = elements?.ToList() ?? new List<MinimapLayoutElement>();
		if (list.Any((MinimapLayoutElement e) => e.Element.StartsWith("bigmap", StringComparison.OrdinalIgnoreCase)))
		{
			return list;
		}
		list.AddRange(VanillaBigmapElements.Select((MinimapLayoutElement e) => e with
		{
			SizeX = null,
			SizeY = null
		}));
		return list;
	}

	public bool Apply(string patchRootDirectory, DiffManifest manifest, string gtaRootPath, IReadOnlyList<MinimapLayoutElement> elements, byte[]? fallbackFrontendXml = null)
	{
		if (elements == null || elements.Count == 0)
		{
			return false;
		}
		List<PatchWorkspaceFile> list = (from f in PatchCustomizationSupport.FindExistingFiles(patchRootDirectory, manifest, "frontend.xml")
			where f.TargetPath.EndsWith("common/data/ui/frontend.xml", StringComparison.OrdinalIgnoreCase)
			select f).ToList();
		if (list.Count == 0)
		{
			Console.WriteLine("[MinimapLayout] frontend.xml не найден в патче. Извлекаем оригинал из update.rpf...");
			try
			{
				list.AddRange(from f in PatchCustomizationSupport.EnsureOriginalsImported(patchRootDirectory, manifest, gtaRootPath, "frontend.xml", DefaultTargetPaths)
					where f.TargetPath.EndsWith("common/data/ui/frontend.xml", StringComparison.OrdinalIgnoreCase)
					select f);
			}
			catch (Exception ex)
			{
				Console.WriteLine("[MinimapLayout] Оригинал frontend.xml не найден в update.rpf (" + ex.Message + ").");
			}
		}
		if (list.Count == 0)
		{
			if (fallbackFrontendXml == null || fallbackFrontendXml.Length == 0)
			{
				Console.WriteLine("[MinimapLayout] frontend.xml отсутствует и эталон не передан - позиция не применена.");
				return false;
			}
			Console.WriteLine("[MinimapLayout] Вписываю эталонный frontend.xml в патч (R2/бандл).");
			PatchWorkspaceFile patchWorkspaceFile = ImportFallbackFrontend(patchRootDirectory, manifest, fallbackFrontendXml);
			if (patchWorkspaceFile != null)
			{
				list.Add(patchWorkspaceFile);
			}
		}
		bool flag = false;
		foreach (PatchWorkspaceFile item in list)
		{
			if (PatchFrontendXml(item.PhysicalPath, elements))
			{
				PatchCustomizationSupport.UpsertPatchAction(manifest, patchRootDirectory, item);
				flag = true;
				Console.WriteLine("[MinimapLayout] Применена раскладка: " + item.TargetPath);
			}
		}
		if (flag)
		{
			PatchCustomizationSupport.RecalculateTotalPatchSize(manifest);
		}
		return flag;
	}

	public static byte[]? PatchFrontendXmlBytes(byte[] frontendXml, IReadOnlyList<MinimapLayoutElement> elements)
	{
		if (frontendXml == null || frontendXml.Length == 0 || elements == null || elements.Count == 0)
		{
			return null;
		}
		string text = Path.Combine(Path.GetTempPath(), $"mg_frontend_{Guid.NewGuid():N}.xml");
		try
		{
			File.WriteAllBytes(text, frontendXml);
			return PatchFrontendXml(text, elements) ? File.ReadAllBytes(text) : null;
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

	public static List<MinimapLayoutElement> WithBackground(IReadOnlyList<MinimapLayoutElement> elements)
	{
		List<MinimapLayoutElement> list = elements?.ToList() ?? new List<MinimapLayoutElement>();
		MinimapLayoutElement minimapLayoutElement = VanillaElements[0];
		MinimapLayoutElement? minimapLayoutElement2 = list.FirstOrDefault((MinimapLayoutElement e) => string.Equals(e.Element, "minimap", StringComparison.OrdinalIgnoreCase));
		decimal num = minimapLayoutElement2?.PosX ?? minimapLayoutElement.PosX;
		decimal num2 = minimapLayoutElement2?.PosY ?? minimapLayoutElement.PosY;
		string[] backgroundElements = BackgroundElements;
		foreach (string name in backgroundElements)
		{
			MinimapLayoutElement minimapLayoutElement3 = VanillaElements.First((MinimapLayoutElement e) => e.Element == name);
			decimal num4 = num + (minimapLayoutElement3.PosX - minimapLayoutElement.PosX);
			decimal posY = num2 + (minimapLayoutElement3.PosY - minimapLayoutElement.PosY);
			int num5 = list.FindIndex((MinimapLayoutElement e) => string.Equals(e.Element, name, StringComparison.OrdinalIgnoreCase));
			if (num5 < 0)
			{
				list.Add(new MinimapLayoutElement(name, num4, posY, minimapLayoutElement3.SizeX, minimapLayoutElement3.SizeY));
				continue;
			}
			MinimapLayoutElement minimapLayoutElement4 = list[num5];
			if (minimapLayoutElement4.PosX > 2m)
			{
				decimal num6 = minimapLayoutElement4.PosX - 9999m;
				minimapLayoutElement4 = minimapLayoutElement4 with
				{
					PosX = ((num6 >= -1m && num6 <= 2m) ? num6 : num4)
				};
			}
			decimal? sizeX = minimapLayoutElement4.SizeX;
			if (sizeX.HasValue)
			{
				decimal valueOrDefault = sizeX.GetValueOrDefault();
				sizeX = minimapLayoutElement4.SizeY;
				if (sizeX.HasValue)
				{
					decimal valueOrDefault2 = sizeX.GetValueOrDefault();
					if (valueOrDefault <= 0.0006m && valueOrDefault2 <= 0.0006m)
					{
						minimapLayoutElement4 = minimapLayoutElement4 with
						{
							SizeX = minimapLayoutElement3.SizeX,
							SizeY = minimapLayoutElement3.SizeY
						};
					}
				}
			}
			list[num5] = minimapLayoutElement4;
		}
		return list;
	}

	public static List<MinimapLayoutElement> WithTransparency(IReadOnlyList<MinimapLayoutElement> elements, bool transparent)
	{
		List<MinimapLayoutElement> list = elements?.ToList() ?? new List<MinimapLayoutElement>();
		if (!transparent)
		{
			return list;
		}
		MinimapLayoutElement minimapLayoutElement = list.FirstOrDefault((MinimapLayoutElement e) => string.Equals(e.Element, "minimap", StringComparison.OrdinalIgnoreCase));
		string[] backgroundElements = BackgroundElements;
		foreach (string name in backgroundElements)
		{
			int num2 = list.FindIndex((MinimapLayoutElement e) => string.Equals(e.Element, name, StringComparison.OrdinalIgnoreCase));
			if (num2 >= 0)
			{
				MinimapLayoutElement minimapLayoutElement2 = list[num2];
				if (minimapLayoutElement2.PosX <= 2m)
				{
					list[num2] = minimapLayoutElement2 with
					{
						PosX = minimapLayoutElement2.PosX + 9999m
					};
				}
			}
			else
			{
				MinimapLayoutElement minimapLayoutElement3 = VanillaElements.First((MinimapLayoutElement e) => e.Element == name);
				list.Add(new MinimapLayoutElement(name, (minimapLayoutElement?.PosX ?? minimapLayoutElement3.PosX) + 9999m, minimapLayoutElement?.PosY ?? minimapLayoutElement3.PosY, minimapLayoutElement3.SizeX, minimapLayoutElement3.SizeY));
			}
		}
		return list;
	}

	public static bool IsBlurHidden(MinimapLayoutElement? blur)
	{
		if ((object)blur != null)
		{
			if (!(blur.PosX > 2m))
			{
				decimal? sizeX = blur.SizeX;
				if (sizeX.HasValue)
				{
					decimal valueOrDefault = sizeX.GetValueOrDefault();
					sizeX = blur.SizeY;
					if (sizeX.HasValue)
					{
						decimal valueOrDefault2 = sizeX.GetValueOrDefault();
						if (valueOrDefault <= 0.0006m)
						{
							return valueOrDefault2 <= 0.0006m;
						}
					}
				}
				return false;
			}
			return true;
		}
		return false;
	}

	private static PatchWorkspaceFile? ImportFallbackFrontend(string patchRootDirectory, DiffManifest manifest, byte[] frontendXml)
	{
		try
		{
			string text = Path.Combine(patchRootDirectory, "patch_files", "common/data/ui/frontend.xml".Replace("/", "\\"));
			string directoryName = Path.GetDirectoryName(text);
			if (!string.IsNullOrWhiteSpace(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			File.WriteAllBytes(text, frontendXml);
			PatchWorkspaceFile patchWorkspaceFile = new PatchWorkspaceFile
			{
				TargetPath = "common/data/ui/frontend.xml",
				PhysicalPath = text,
				ActionType = ActionType.Import
			};
			PatchCustomizationSupport.UpsertPatchAction(manifest, patchRootDirectory, patchWorkspaceFile);
			return patchWorkspaceFile;
		}
		catch (Exception ex)
		{
			Console.WriteLine("[MinimapLayout] Не удалось вписать эталонный frontend.xml: " + ex.Message);
			return null;
		}
	}

	public static MinimapLayoutElement? ReadElementCoords(byte[] frontendXml, string element = "minimap")
	{
		if (frontendXml == null || frontendXml.Length == 0)
		{
			return null;
		}
		string input;
		try
		{
			input = Encoding.UTF8.GetString(frontendXml);
		}
		catch
		{
			return null;
		}
		Match match = new Regex("<data\\s+name=\"" + Regex.Escape(element) + "\"[^>]*>", RegexOptions.IgnoreCase).Match(input);
		if (!match.Success)
		{
			return null;
		}
		string value = match.Value;
		if (TryReadAttr(value, "posX", out var value2) && TryReadAttr(value, "posY", out var value3) && TryReadAttr(value, "sizeX", out var value4) && TryReadAttr(value, "sizeY", out var value5))
		{
			return new MinimapLayoutElement(element, value2, value3, value4, value5);
		}
		return null;
	}

	private static bool TryReadAttr(string tag, string attribute, out decimal value)
	{
		value = 0m;
		Match match = Regex.Match(tag, attribute + "\\s*=\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase);
		if (match.Success)
		{
			return decimal.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
		}
		return false;
	}

	private static bool PatchFrontendXml(string physicalPath, IReadOnlyList<MinimapLayoutElement> elements)
	{
		string text;
		try
		{
			text = Encoding.UTF8.GetString(File.ReadAllBytes(physicalPath));
		}
		catch (Exception ex)
		{
			Console.WriteLine("[MinimapLayout] Не удалось прочитать " + physicalPath + ": " + ex.Message);
			return false;
		}
		bool flag = false;
		foreach (MinimapLayoutElement element in elements)
		{
			Regex regex = new Regex("<data\\s+name=\"" + Regex.Escape(element.Element) + "\"[^>]*>", RegexOptions.IgnoreCase);
			bool replacedHere = false;
			string text2 = regex.Replace(text, (Match match) =>
			{
				string value = match.Value;
				value = SetAttribute(value, "posX", element.PosX);
				value = SetAttribute(value, "posY", element.PosY);
				decimal? sizeX = element.SizeX;
				if (sizeX.HasValue)
				{
					decimal valueOrDefault = sizeX.GetValueOrDefault();
					value = SetAttribute(value, "sizeX", valueOrDefault);
				}
				sizeX = element.SizeY;
				if (sizeX.HasValue)
				{
					decimal valueOrDefault2 = sizeX.GetValueOrDefault();
					value = SetAttribute(value, "sizeY", valueOrDefault2);
				}
				replacedHere = true;
				return value;
			});
			if (replacedHere)
			{
				text = text2;
				flag = true;
				continue;
			}
			Console.WriteLine($"[MinimapLayout] Элемент '{element.Element}' не найден в {Path.GetFileName(physicalPath)} - пропущен.");
		}
		if (!flag)
		{
			return false;
		}
		try
		{
			File.WriteAllBytes(physicalPath, Encoding.UTF8.GetBytes(text));
			return true;
		}
		catch (Exception ex2)
		{
			Console.WriteLine("[MinimapLayout] Не удалось записать " + physicalPath + ": " + ex2.Message);
			return false;
		}
	}

	private static string SetAttribute(string tag, string attribute, decimal value)
	{
		string text = value.ToString(CultureInfo.InvariantCulture);
		return Regex.Replace(tag, attribute + "\\s*=\\s*\"[^\"]*\"", attribute + "=\"" + text + "\"", RegexOptions.IgnoreCase);
	}
}
