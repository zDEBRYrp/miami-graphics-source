using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Parser;

public class CleanManifestBuilder
{
	public CleanManifestBuildResult Build(string rpfPath, string exeVersion, string outDir, bool writeBlobs = true, string logicalName = "update.rpf", Action<string> log = null)
	{
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		Stopwatch sw = Stopwatch.StartNew();
		Directory.CreateDirectory(outDir);
		string blobDir = Path.Combine(outDir, "blobs");
		if (writeBlobs)
		{
			if (Directory.Exists(blobDir) && Directory.EnumerateFileSystemEntries(blobDir).Any())
			{
				throw new InvalidOperationException("blobs/ не пуст: " + blobDir + ". Генератор пишет только в чистую папку - удали её или укажи другой outDir.");
			}
			Directory.CreateDirectory(blobDir);
		}
		CleanUpdateManifest manifest = new CleanUpdateManifest
		{
			ExeVersion = exeVersion,
			StatsOnly = !writeBlobs,
			SourceFileSize = new FileInfo(rpfPath).Length
		};
		log("SHA-256 исходного файла…");
		manifest.SourceFileSha256 = Sha256File(rpfPath);
		Dictionary<string, (long Size, string Encoding)> blobIndex = new Dictionary<string, (long, string)>(StringComparer.Ordinal);
		int dupLeaves = 0;
		long processedReal = 0L;
		using (FileStream stream = new FileStream(rpfPath, FileMode.Open, FileAccess.Read, FileShare.Read))
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, logicalName);
			WalkDir(rageArchiveWrapper.Root, "");
		}
		manifest.BlobBaseUrl = null;
		string text = Path.Combine(outDir, writeBlobs ? "update_manifest.json" : "update_manifest.noblobs.json");
		byte[] array = JsonSerializer.SerializeToUtf8Bytes(manifest, new JsonSerializerOptions
		{
			DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault
		});
		File.WriteAllBytes(text, array);
		long num = 0L;
		foreach (var value2 in blobIndex.Values)
		{
			num += value2.Size;
		}
		return new CleanManifestBuildResult
		{
			Manifest = manifest,
			GeneratedAt = DateTime.UtcNow,
			ManifestPath = text,
			ManifestSha256 = Sha256Hex(array),
			UniqueBlobs = blobIndex.Count,
			BlobBytes = num,
			DuplicateLeaves = dupLeaves,
			Elapsed = sw.Elapsed
		};
		void AddLeaf(string path, IArchiveFile file)
		{
			byte[] array2 = ReadRealStrict(path, file);
			string text2 = Sha256Hex(array2);
			CleanManifestEntry cleanManifestEntry = new CleanManifestEntry
			{
				Path = path,
				Name = file.Name,
				Sha256 = text2,
				RealSize = array2.Length,
				StoredSize = StoredSize(file),
				IsResource = (file is IArchiveResourceFile)
			};
			if (!blobIndex.TryGetValue(text2, out (long, string) value))
			{
				value = (writeBlobs ? WriteBlob(text2, array2) : (0L, null));
				blobIndex[text2] = value;
			}
			else
			{
				dupLeaves++;
			}
			(cleanManifestEntry.BlobSize, cleanManifestEntry.BlobEncoding) = value;
			manifest.Entries.Add(cleanManifestEntry);
			manifest.LeafCount++;
			manifest.TotalRealBytes += cleanManifestEntry.RealSize;
			manifest.TotalStoredBytes += cleanManifestEntry.StoredSize;
			processedReal += cleanManifestEntry.RealSize;
			if (manifest.LeafCount % 2000 == 0)
			{
				log($"{manifest.LeafCount:N0} листов, {processedReal / 1048576:N0} МБ real, {sw.Elapsed.TotalSeconds:F0}с…");
			}
		}
		void AddNestedRpf(string path, IArchiveBinaryFile bin)
		{
			byte[] array2 = ReadRealStrict(path, bin);
			manifest.Entries.Add(new CleanManifestEntry
			{
				Path = path,
				Name = bin.Name,
				Sha256 = Sha256Hex(array2),
				RealSize = array2.Length,
				StoredSize = StoredSize(bin),
				IsNestedRpf = true
			});
			manifest.NestedRpfCount++;
			using MemoryStream stream2 = new MemoryStream(array2, writable: false);
			RageArchiveWrapper7 rageArchiveWrapper2;
			try
			{
				rageArchiveWrapper2 = RageArchiveWrapper7.Open(stream2, bin.Name, leaveOpen: true);
			}
			catch (Exception innerException)
			{
				throw new InvalidOperationException("Не открылся вложенный rpf чистого апдейта: " + path, innerException);
			}
			using (rageArchiveWrapper2)
			{
				WalkDir(rageArchiveWrapper2.Root, path + "/");
			}
		}
		static byte[] ReadRealStrict(string path, IArchiveFile file)
		{
			try
			{
				return RpfRealBytes.Get(file);
			}
			catch (Exception innerException)
			{
				throw new InvalidOperationException("Нечитаемая запись чистого апдейта: " + path, innerException);
			}
		}
		void WalkDir(IArchiveDirectory dir, string prefix)
		{
			IArchiveFile[] files = dir.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				string path = prefix + archiveFile.Name.ToLowerInvariant();
				if (archiveFile is IArchiveBinaryFile bin && archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
				{
					AddNestedRpf(path, bin);
				}
				else
				{
					AddLeaf(path, archiveFile);
				}
			}
			IArchiveDirectory[] directories = dir.GetDirectories();
			foreach (IArchiveDirectory archiveDirectory in directories)
			{
				WalkDir(archiveDirectory, prefix + archiveDirectory.Name.ToLowerInvariant() + "/");
			}
		}
		(long Size, string Encoding) WriteBlob(string sha, byte[] real)
		{
			byte[] array2;
			string item;
			using (MemoryStream memoryStream = new MemoryStream())
			{
				using (DeflateStream deflateStream = new DeflateStream(memoryStream, CompressionLevel.Optimal, leaveOpen: true))
				{
					deflateStream.Write(real, 0, real.Length);
				}
				if (memoryStream.Length < real.Length)
				{
					array2 = memoryStream.ToArray();
					item = "deflate";
				}
				else
				{
					array2 = real;
					item = "raw";
				}
			}
			string text2 = Path.Combine(blobDir, sha);
			string text3 = text2 + ".tmp";
			File.WriteAllBytes(text3, array2);
			File.Move(text3, text2, overwrite: true);
			return (Size: array2.LongLength, Encoding: item);
		}
	}

	private static long StoredSize(IArchiveFile file)
	{
		return file.Size;
	}

	private static string Sha256Hex(byte[] data)
	{
		using SHA256 sHA = SHA256.Create();
		return Convert.ToHexString(sHA.ComputeHash(data)).ToLowerInvariant();
	}

	private static string Sha256File(string path)
	{
		using SHA256 sHA = SHA256.Create();
		using FileStream inputStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576);
		return Convert.ToHexString(sHA.ComputeHash(inputStream)).ToLowerInvariant();
	}
}
