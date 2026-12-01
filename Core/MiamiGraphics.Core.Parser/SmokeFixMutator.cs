using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RageLib.GTA5.ResourceWrappers.PC.Particles;
using RageLib.Helpers;
using RageLib.ResourceWrappers;

namespace MiamiGraphics.Core.Parser;

public sealed class SmokeFixMutator : IPatchMutator
{
	private sealed class PatchResult
	{
		public bool Modified { get; set; }

		public List<string> MissingTextureNames { get; } = new List<string>();
	}

	private static readonly string DefaultSmokeAssetsDirectory = ResolveBundledSmokeDir();

	private readonly string _smokeAssetsDirectory;

	public string Name => "Smoke Fix Mutator";

	public SmokeFixMutator(string smokeAssetsDirectory = null)
	{
		_smokeAssetsDirectory = (string.IsNullOrWhiteSpace(smokeAssetsDirectory) ? DefaultSmokeAssetsDirectory : smokeAssetsDirectory);
	}

	private static string ResolveBundledSmokeDir()
	{
		string text = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "additionals", "smoke");
		if (Directory.Exists(text))
		{
			return text;
		}
		string text2 = AppDomain.CurrentDomain.BaseDirectory;
		for (int i = 0; i < 8; i++)
		{
			if (string.IsNullOrEmpty(text2))
			{
				break;
			}
			string text3 = Path.Combine(text2, "additionals", "smoke");
			if (Directory.Exists(text3))
			{
				return text3;
			}
			text2 = Path.GetDirectoryName(text2);
		}
		string text4 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "additionals", "smoke");
		if (Directory.Exists(text4))
		{
			return text4;
		}
		return string.Empty;
	}

	public void Apply(string patchRootDirectory, DiffManifest manifest, string gtaRootPath)
	{
		if (string.IsNullOrWhiteSpace(patchRootDirectory))
		{
			throw new ArgumentNullException("patchRootDirectory");
		}
		if (manifest?.Actions == null || manifest.Actions.Count == 0)
		{
			Console.WriteLine("[SmokeFix] Манифест пуст. Пропуск.");
			return;
		}
		string text = Path.Combine(_smokeAssetsDirectory, "ptfx_smoke_new_plumes.dds");
		string text2 = Path.Combine(_smokeAssetsDirectory, "ptfx_smoke_wispy_anim.dds");
		if (!File.Exists(text) || !File.Exists(text2))
		{
			Console.ForegroundColor = ConsoleColor.Yellow;
			Console.WriteLine("[SmokeFix] DDS для фикса дыма не найдены.");
			Console.WriteLine("           " + text);
			Console.WriteLine("           " + text2);
			Console.ResetColor();
			return;
		}
		List<PatchAction> list = manifest.Actions.Where((PatchAction a) => !string.IsNullOrWhiteSpace(a.TargetPath) && a.TargetPath.EndsWith("core.ypt", StringComparison.OrdinalIgnoreCase) && (a.Type == ActionType.Replace || a.Type == ActionType.Import) && !a.IsWholeReplaceNestedRpf).ToList();
		if (list.Count == 0)
		{
			Console.WriteLine("[SmokeFix] В manifest нет core.ypt для патчинга.");
			return;
		}
		Console.WriteLine($"[SmokeFix] Найдено core.ypt для патчинга: {list.Count}");
		foreach (PatchAction item in list)
		{
			string text3 = (Path.IsPathRooted(item.SourcePath) ? item.SourcePath : Path.Combine(patchRootDirectory, item.SourcePath));
			text3 = text3.Replace('/', '\\');
			if (!File.Exists(text3))
			{
				Console.ForegroundColor = ConsoleColor.Yellow;
				Console.WriteLine("  -> [SmokeFix] core.ypt не найден: " + text3);
				Console.ResetColor();
				continue;
			}
			Console.WriteLine("  -> [SmokeFix] Патчим: " + item.TargetPath);
			try
			{
				PatchResult patchResult = PatchSingleYpt(text3, text, text2);
				Console.ForegroundColor = (patchResult.Modified ? ConsoleColor.Green : ConsoleColor.Yellow);
				if (patchResult.Modified)
				{
					Console.WriteLine("     [OK] Дым успешно обновлён.");
				}
				else
				{
					Console.WriteLine("     [SKIP] В этом core.ypt smoke texture entry не найдены.");
				}
				if (patchResult.MissingTextureNames.Any())
				{
					Console.ForegroundColor = ConsoleColor.DarkYellow;
					Console.WriteLine("     [WARN] Отсутствуют entry: " + string.Join(", ", patchResult.MissingTextureNames));
				}
				Console.ResetColor();
			}
			catch (Exception ex)
			{
				Console.ForegroundColor = ConsoleColor.Red;
				Console.WriteLine("     [ERROR] " + item.TargetPath + ": " + ex.Message);
				Console.ResetColor();
				throw;
			}
		}
	}

	private static PatchResult PatchSingleYpt(string yptPath, string plumesDdsPath, string wispyDdsPath)
	{
		PatchResult patchResult = new PatchResult();
		ParticlesFileWrapper_GTA5_pc particlesFileWrapper_GTA5_pc = new ParticlesFileWrapper_GTA5_pc();
		particlesFileWrapper_GTA5_pc.Load(yptPath);
		ITextureList textureList = particlesFileWrapper_GTA5_pc.Particles?.TextureDictionary?.Textures;
		if (textureList == null)
		{
			return patchResult;
		}
		ITexture texture = textureList.FirstOrDefault((ITexture t) => t.Name.Equals("ptfx_smoke_new_plumes", StringComparison.OrdinalIgnoreCase));
		if (texture != null)
		{
			DDSIO.LoadTextureData(texture, plumesDdsPath);
			Console.WriteLine("     [SmokeFix] Обновлена: ptfx_smoke_new_plumes");
			patchResult.Modified = true;
		}
		else
		{
			patchResult.MissingTextureNames.Add("ptfx_smoke_new_plumes");
		}
		ITexture texture2 = textureList.FirstOrDefault((ITexture t) => t.Name.Equals("ptfx_smoke_wispy_anim", StringComparison.OrdinalIgnoreCase));
		if (texture2 != null)
		{
			DDSIO.LoadTextureData(texture2, wispyDdsPath);
			Console.WriteLine("     [SmokeFix] Обновлена: ptfx_smoke_wispy_anim");
			patchResult.Modified = true;
		}
		else
		{
			patchResult.MissingTextureNames.Add("ptfx_smoke_wispy_anim");
		}
		if (patchResult.Modified)
		{
			particlesFileWrapper_GTA5_pc.Save(yptPath);
		}
		return patchResult;
	}
}
