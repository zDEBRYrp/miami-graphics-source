using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class DlcRpfArmorImporter
{
	private sealed class ResourceCandidate
	{
		public string Path { get; set; }

		public byte[] Bytes { get; set; }
	}

	private static readonly Dictionary<uint, string> SamplerHashToName = new Dictionary<uint, string>
	{
		{ 1297270271u, "DiffuseSampler" },
		{ 3421108409u, "DiffuseSampler2" },
		{ 3085081747u, "DiffuseSamplerPhase2" },
		{ 3829193492u, "DiffuseSamplerPoint" },
		{ 3253874025u, "DiffuseTexSampler" },
		{ 1203514904u, "BumpSampler" },
		{ 385506766u, "SpecSampler" },
		{ 524513185u, "TextureSamplerDiffPal" },
		{ 3392782338u, "VolumeSampler" }
	};

	private static readonly string[] PlaceholderTextureNames = new string[10] { "givemechecker", "checker", "checkertexture", "default", "none", "null", "missing", "blank", "todo", "fixme" };

	private static readonly Regex YddNameRegex = new Regex("^task_\\d+_u\\.ydd$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static void Log(string s)
	{
	}

	public static ArmorInspectionResult Inspect(string dlcRpfPath, string previewOutputDir, CancellationToken ct = default(CancellationToken))
	{
		ArmorInspectionResult report = new ArmorInspectionResult
		{
			DlcRpfPath = dlcRpfPath
		};
		if (string.IsNullOrWhiteSpace(dlcRpfPath))
		{
			report.ErrorMessage = Loc.T("error.rpfPathEmpty");
			return report;
		}
		if (!File.Exists(dlcRpfPath))
		{
			report.ErrorMessage = Loc.T("error.fileNotFoundAt", ("path", dlcRpfPath));
			return report;
		}
		try
		{
			Directory.CreateDirectory(previewOutputDir);
		}
		catch (Exception ex)
		{
			report.ErrorMessage = Loc.T("error.previewDirCreateFailed", ("reason", ex.Message));
			return report;
		}
		try
		{
			Log("open RPF: " + dlcRpfPath);
			using FileStream stream = File.Open(dlcRpfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, Path.GetFileName(dlcRpfPath), leaveOpen: true);
			List<ResourceCandidate> list = new List<ResourceCandidate>();
			List<ResourceCandidate> ytds = new List<ResourceCandidate>();
			CollectResourceCandidates(rageArchiveWrapper.Root, "", list, ytds);
			Log($"found YDD={list.Count} YTD={ytds.Count}");
			if (list.Count == 0)
			{
				report.Warnings.Add(Loc.T("error.rpfNoYdd"));
				return report;
			}
			List<ResourceCandidate> list2 = list.Where((ResourceCandidate c) => YddNameRegex.IsMatch(Path.GetFileName(c.Path))).ToList();
			if (list2.Count == 0)
			{
				Log("no canonical task_*_u.ydd found - falling back to all YDDs");
				list2 = list;
				report.Warnings.Add(Loc.T("error.rpfNoCanonicalYdd"));
			}
			List<List<ResourceCandidate>> list3 = (from g in list2.GroupBy((ResourceCandidate c) => FolderKeyOf(c.Path), StringComparer.OrdinalIgnoreCase)
				select g.ToList()).ToList();
			List<ResourceCandidate> list4 = new List<ResourceCandidate>(list2.Count);
			int num = list3.Max((List<ResourceCandidate> g) => g.Count);
			for (int num2 = 0; num2 < num; num2++)
			{
				foreach (List<ResourceCandidate> item in list3)
				{
					if (num2 < item.Count)
					{
						list4.Add(item[num2]);
					}
				}
			}
			Log($"round-robin order across {list3.Count} folder(s): " + string.Join(", ", list3.Select((List<ResourceCandidate> g) => $"{FolderKeyOf(g[0].Path)}={g.Count}")));
			int num3 = Math.Max(1, Math.Min(4, Environment.ProcessorCount));
			Log($"parallel GLB generation: {list4.Count} candidates × {num3} workers");
			object resultsLock = new object();
			bool flag = false;
			try
			{
				Parallel.ForEach(list4, new ParallelOptions
				{
					MaxDegreeOfParallelism = num3,
					CancellationToken = ct
				}, (ResourceCandidate yddCand) =>
				{
					try
					{
						ArmorCandidateReport armorCandidateReport = InspectYddCandidate(yddCand, ytds, previewOutputDir, generatePreview: true);
						if (armorCandidateReport != null)
						{
							lock (resultsLock)
							{
								report.Candidates.Add(armorCandidateReport);
								return;
							}
						}
					}
					catch (Exception ex4)
					{
						lock (resultsLock)
						{
							report.Warnings.Add(Loc.T("error.inspectFailed", ("path", yddCand.Path), ("reason", ex4.GetType().Name + ": " + ex4.Message)));
						}
						Log($"yddCandidate fail: {yddCand.Path}: {ex4}");
					}
				});
			}
			catch (OperationCanceledException)
			{
				flag = true;
			}
			report.Candidates.Sort((ArmorCandidateReport a, ArmorCandidateReport b) =>
			{
				int num4 = GenderRank(a.YddInternalPath);
				int num5 = GenderRank(b.YddInternalPath);
				return (num4 != num5) ? num4.CompareTo(num5) : string.Compare(a.YddInternalPath, b.YddInternalPath, StringComparison.OrdinalIgnoreCase);
			});
			if (flag)
			{
				report.Warnings.Add(Loc.T("error.inspectCancelled", ("done", report.Candidates.Count), ("total", list2.Count)));
				Log($"inspection cancelled after {report.Candidates.Count}/{list2.Count} candidates");
			}
		}
		catch (Exception ex3)
		{
			report.ErrorMessage = Loc.T("error.rpfOpenFailed", ("reason", ex3.GetType().Name + ": " + ex3.Message));
			Log($"open fail: {ex3}");
		}
		return report;
		static string FolderKeyOf(string path)
		{
			int num4 = path.LastIndexOf('/');
			string[] array = ((num4 < 0) ? "" : path.Substring(0, num4)).Split(new char[1] { '/' }, StringSplitOptions.RemoveEmptyEntries);
			if (array.Length == 0)
			{
				return "";
			}
			return array[^1];
		}
	}

	private static int GenderRank(string yddInternalPath)
	{
		string text = (yddInternalPath ?? "").Replace('\\', '/');
		int num = text.LastIndexOf('/');
		string obj = ((num < 0) ? "" : text.Substring(0, num));
		string text2 = obj.Substring(obj.LastIndexOf('/') + 1);
		if (text2.StartsWith("mp_m_freemode_01", StringComparison.OrdinalIgnoreCase))
		{
			return 0;
		}
		if (text2.StartsWith("mp_f_freemode_01", StringComparison.OrdinalIgnoreCase))
		{
			return 2;
		}
		return 1;
	}

	private static ArmorCandidateReport InspectYddCandidate(ResourceCandidate yddCand, List<ResourceCandidate> allYtds, string previewOutputDir, bool generatePreview)
	{
		byte[] bytes = yddCand.Bytes;
		if (bytes == null || bytes.Length == 0)
		{
			return new ArmorCandidateReport
			{
				YddInternalPath = yddCand.Path,
				YddName = Path.GetFileName(yddCand.Path),
				ParseError = Loc.T("error.yddBytesExtractFailed")
			};
		}
		YddFile yddFile = new YddFile();
		try
		{
			yddFile.Load(bytes);
		}
		catch (Exception ex)
		{
			ArmorCandidateReport armorCandidateReport = new ArmorCandidateReport();
			armorCandidateReport.YddInternalPath = yddCand.Path;
			armorCandidateReport.YddName = Path.GetFileName(yddCand.Path);
			armorCandidateReport.ParseError = Loc.T("error.yddParseFailed", ("reason", ex.GetType().Name + ": " + ex.Message));
			return armorCandidateReport;
		}
		Drawable[] drawables = yddFile.Drawables;
		if (drawables == null || drawables.Length == 0)
		{
			return new ArmorCandidateReport
			{
				YddInternalPath = yddCand.Path,
				YddName = Path.GetFileName(yddCand.Path),
				ParseError = Loc.T("error.yddNoDrawable")
			};
		}
		Drawable drawable = drawables.FirstOrDefault((Drawable d) => d?.DrawableModels?.High != null && d.DrawableModels.High.Length != 0);
		if (drawable == null)
		{
			return new ArmorCandidateReport
			{
				YddInternalPath = yddCand.Path,
				YddName = Path.GetFileName(yddCand.Path),
				ParseError = Loc.T("error.yddNoHighLod")
			};
		}
		ArmorCandidateReport armorCandidateReport2 = new ArmorCandidateReport
		{
			YddInternalPath = yddCand.Path,
			YddName = Path.GetFileName(yddCand.Path),
			DrawableInternalName = (drawable.Name ?? "<unnamed>")
		};
		ShaderFX[] array = drawable.ShaderGroup?.Shaders?.data_items;
		if (array != null)
		{
			foreach (ShaderFX shaderFX in array)
			{
				if (shaderFX?.ParametersList?.Parameters == null || shaderFX.ParametersList.Hashes == null)
				{
					continue;
				}
				for (int num2 = 0; num2 < shaderFX.ParametersList.Parameters.Length; num2++)
				{
					ShaderParameter shaderParameter = shaderFX.ParametersList.Parameters[num2];
					if (shaderParameter != null)
					{
						uint num3 = (uint)shaderFX.ParametersList.Hashes[num2];
						if (shaderParameter.Data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name))
						{
							string samplerName = ResolveSamplerName(num3) ?? $"param_{num3:X8}";
							armorCandidateReport2.SamplerExpectations.Add(new SamplerExpectation
							{
								SamplerName = samplerName,
								ExpectedTextureName = textureBase.Name
							});
						}
					}
				}
			}
		}
		string dirPart = GetDirPart(yddCand.Path);
		HashSet<string> allInnerNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (ResourceCandidate allYtd in allYtds)
		{
			if (!StringComparer.OrdinalIgnoreCase.Equals(GetDirPart(allYtd.Path), dirPart))
			{
				continue;
			}
			YtdReport ytdReport = ReadYtdInfo(allYtd);
			armorCandidateReport2.CandidateYtds.Add(ytdReport);
			foreach (string innerTextureName in ytdReport.InnerTextureNames)
			{
				allInnerNames.Add(innerTextureName);
			}
		}
		TextureDictionary textureDictionary = drawable.ShaderGroup?.TextureDictionary;
		if (textureDictionary?.Textures?.data_items != null)
		{
			Texture[] data_items = textureDictionary.Textures.data_items;
			foreach (Texture texture in data_items)
			{
				if (texture != null && !string.IsNullOrEmpty(texture.Name))
				{
					allInnerNames.Add(texture.Name);
				}
			}
		}
		List<string> list = (armorCandidateReport2.MissingExpectedDiffuses = (from name in (from s in armorCandidateReport2.SamplerExpectations
				select s.ExpectedTextureName into n
				where !string.IsNullOrEmpty(n)
				select n).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
			where !allInnerNames.Contains(name)
			select name).ToList());
		List<string> list3 = list.Where((string n) => !LooksLikePlaceholderName(n)).ToList();
		armorCandidateReport2.HasNameMismatch = list3.Count > 0;
		if (armorCandidateReport2.HasNameMismatch && list.Count >= 1 && armorCandidateReport2.CandidateYtds.Count >= 1)
		{
			string text = PickLikelyDiffuse(list);
			YtdReport ytdReport2 = armorCandidateReport2.CandidateYtds.FirstOrDefault((YtdReport y) => y.InnerTextureNames.Count > 0);
			string text2 = ytdReport2?.InnerTextureNames.FirstOrDefault();
			if (ytdReport2 != null && !string.IsNullOrEmpty(text2) && !string.IsNullOrEmpty(text) && !LooksLikePlaceholderName(text))
			{
				armorCandidateReport2.SuggestedRename = new TextureRenameSuggestion
				{
					YtdInternalPath = ytdReport2.InternalPath,
					OldTextureName = text2,
					NewTextureName = text
				};
			}
		}
		if (!generatePreview)
		{
			Log("preview SKIPPED (over budget) for " + yddCand.Path);
			return armorCandidateReport2;
		}
		try
		{
			string text3 = null;
			string text4 = null;
			if (armorCandidateReport2.HasNameMismatch && list.Count >= 1 && armorCandidateReport2.CandidateYtds.Count > 0)
			{
				string text5 = armorCandidateReport2.CandidateYtds.Select((YtdReport y) => y.InnerTextureNames.FirstOrDefault()).FirstOrDefault((string n) => !string.IsNullOrEmpty(n));
				string text6 = PickLikelyDiffuse(list);
				if (!string.IsNullOrEmpty(text5) && !string.IsNullOrEmpty(text6) && !LooksLikePlaceholderName(text6))
				{
					text3 = text5;
					text4 = text6;
				}
			}
			List<byte[]> list4 = new List<byte[]>();
			foreach (ResourceCandidate allYtd2 in allYtds)
			{
				if (!StringComparer.OrdinalIgnoreCase.Equals(GetDirPart(allYtd2.Path), dirPart) || allYtd2.Bytes == null || allYtd2.Bytes.Length == 0)
				{
					continue;
				}
				byte[] array2 = allYtd2.Bytes;
				if (text3 != null && text4 != null)
				{
					YtdRenameResult ytdRenameResult = YtdRenamer.RenameInnerTexture(array2, text3, text4);
					if (ytdRenameResult.Success && ytdRenameResult.OutputBytes != null)
					{
						array2 = ytdRenameResult.OutputBytes;
					}
				}
				list4.Add(array2);
			}
			string path = SanitizeForFile(yddCand.Path) + ".glb";
			string text7 = Path.Combine(previewOutputDir, path);
			if (YddToGltfConverter.ConvertBytesAsync(bytes, list4, text7).GetAwaiter().GetResult() && File.Exists(text7))
			{
				armorCandidateReport2.PreviewGlbPath = text7;
				Log("preview ok: " + text7);
			}
			else
			{
				Log("preview NOT generated for " + yddCand.Path);
			}
		}
		catch (Exception ex2)
		{
			Log($"preview fail {yddCand.Path}: {ex2.GetType().Name}: {ex2.Message}");
		}
		return armorCandidateReport2;
	}

	private static YtdReport ReadYtdInfo(ResourceCandidate ytdCand)
	{
		YtdReport ytdReport = new YtdReport
		{
			InternalPath = ytdCand.Path,
			FileName = Path.GetFileName(ytdCand.Path)
		};
		if (ytdCand.Bytes == null || ytdCand.Bytes.Length == 0)
		{
			ytdReport.ParseError = "no bytes (export failed during walk)";
			return ytdReport;
		}
		try
		{
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(ytdCand.Bytes);
			Texture[] array = ytdFile.TextureDict?.Textures?.data_items;
			if (array != null)
			{
				Texture[] array2 = array;
				foreach (Texture texture in array2)
				{
					if (texture != null && !string.IsNullOrEmpty(texture.Name))
					{
						ytdReport.InnerTextureNames.Add(texture.Name);
					}
				}
			}
		}
		catch (Exception ex)
		{
			ytdReport.ParseError = ex.GetType().Name + ": " + ex.Message;
		}
		return ytdReport;
	}

	private static string ResolveSamplerName(uint hash)
	{
		if (!SamplerHashToName.TryGetValue(hash, out var value))
		{
			return null;
		}
		return value;
	}

	private static bool IsDiffuseSampler(string name)
	{
		return name?.StartsWith("Diffuse", StringComparison.OrdinalIgnoreCase) ?? false;
	}

	private static bool LooksLikePlaceholderName(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		string text = name.ToLowerInvariant();
		string[] placeholderTextureNames = PlaceholderTextureNames;
		foreach (string text2 in placeholderTextureNames)
		{
			if (text == text2 || text.Contains(text2))
			{
				return true;
			}
		}
		return false;
	}

	private static string PickLikelyDiffuse(List<string> candidates)
	{
		if (candidates == null || candidates.Count == 0)
		{
			return null;
		}
		if (candidates.Count == 1)
		{
			return candidates[0];
		}
		string[] nonDiffuseSuffixes = new string[13]
		{
			"_map", "_normal", "_nrm", "_n", "_spec", "_specular", "_s", "_bump", "_bumpmap", "_glow",
			"_emissive", "_em", "_alpha"
		};
		List<string> list = candidates.Where((string c) => !LooksLikeNonDiffuse(c)).ToList();
		if (list.Count == 0)
		{
			return candidates[0];
		}
		return list.OrderBy((string c) => c.Length).First();
		bool LooksLikeNonDiffuse(string n)
		{
			if (string.IsNullOrEmpty(n))
			{
				return false;
			}
			string text = n.ToLowerInvariant();
			string[] array = nonDiffuseSuffixes;
			foreach (string value in array)
			{
				if (text.EndsWith(value, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
			return false;
		}
	}

	private static void CollectResourceCandidates(IArchiveDirectory dir, string prefix, List<ResourceCandidate> ydd, List<ResourceCandidate> ytd)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			string text = (string.IsNullOrEmpty(prefix) ? archiveFile.Name : (prefix + "/" + archiveFile.Name));
			if (archiveFile.Name.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))
			{
				byte[] array = TryExportBytes(archiveFile, text);
				if (array != null)
				{
					ydd.Add(new ResourceCandidate
					{
						Path = text,
						Bytes = array
					});
				}
			}
			else if (archiveFile.Name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
			{
				byte[] array2 = TryExportBytes(archiveFile, text);
				if (array2 != null)
				{
					ytd.Add(new ResourceCandidate
					{
						Path = text,
						Bytes = array2
					});
				}
			}
			if (!archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(archiveFile is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			try
			{
				using Stream stream = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				CollectResourceCandidates(rageArchiveWrapper.Root, text, ydd, ytd);
			}
			catch (Exception ex)
			{
				Log($"  nested RPF {text} не открылся: {ex.GetType().Name}: {ex.Message}");
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			string prefix2 = (string.IsNullOrEmpty(prefix) ? archiveDirectory.Name : (prefix + "/" + archiveDirectory.Name));
			CollectResourceCandidates(archiveDirectory, prefix2, ydd, ytd);
		}
	}

	private static byte[] TryExportBytes(IArchiveFile f, string pathForLog)
	{
		try
		{
			using MemoryStream memoryStream = new MemoryStream();
			f.Export(memoryStream);
			return memoryStream.ToArray();
		}
		catch (Exception ex)
		{
			Log($"  export fail {pathForLog}: {ex.GetType().Name}: {ex.Message}");
			return null;
		}
	}

	private static string GetDirPart(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return "";
		}
		int num = path.LastIndexOf('/');
		if (num >= 0)
		{
			return path.Substring(0, num);
		}
		return "";
	}

	private static string SanitizeForFile(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "candidate";
		}
		char[] invalid = Path.GetInvalidFileNameChars();
		return new string(s.Select((char c) => (!Enumerable.Contains(invalid, c) && c != '/' && c != '\\') ? c : '_').ToArray());
	}
}
