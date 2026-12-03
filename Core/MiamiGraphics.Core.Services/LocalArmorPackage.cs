using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;
using MiamiGraphics.Core.Services.Armor;

namespace MiamiGraphics.Core.Services;

/// <summary>Extracts only freemode armour drawable and texture files from local RPF/ZIP packages.</summary>
public static class LocalArmorPackage
{
    private static readonly Regex PedFolder = new("^mp_[mf]_freemode_01[a-z0-9_]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ArmorFile = new("^task_(?:[0-9]+_u\\.ydd|diff_[0-9]+_[a-z0-9]+_uni\\.ytd)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private const long MaxArchive = 2L * 1024 * 1024 * 1024;
    private const long MaxAssets = 256L * 1024 * 1024;

    public static (int Files, int Folders) Build(string input, string output, string keysDirectory)
    {
        if (!File.Exists(input)) throw new FileNotFoundException("Файл брони не найден.", input);
        var ext = Path.GetExtension(input);
        if (!ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".rpf", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Выбери ZIP или RPF с бронёй.");
        if (new FileInfo(input).Length > MaxArchive) throw new InvalidDataException("Архив слишком большой.");
        GTA5Constants.LoadFromPath(keysDirectory);
        var folders = new Dictionary<string, Dictionary<string, SyntheticArmorRpfBuilder.FileEntry>>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        int count = 0;
        void Scan(IArchiveDirectory dir, string folder, int depth)
        {
            if (depth > 12) throw new InvalidDataException("Слишком глубокая вложенность RPF.");
            foreach (IArchiveFile file in dir.GetFiles())
            {
                if (PedFolder.IsMatch(folder) && ArmorFile.IsMatch(file.Name))
                {
                    using var bytes = new MemoryStream(); file.Export(bytes);
                    if (bytes.Length == 0 || bytes.Length > 32 * 1024 * 1024) throw new InvalidDataException("Некорректный размер файла брони: " + file.Name);
                    total += bytes.Length;
                    if (total > MaxAssets || ++count > 10000) throw new InvalidDataException("Слишком много данных брони в архиве.");
                    if (!folders.TryGetValue(folder, out var group)) folders[folder] = group = new(StringComparer.OrdinalIgnoreCase);
                    group[file.Name] = new SyntheticArmorRpfBuilder.FileEntry { FileName = file.Name, FileBytes = bytes.ToArray(), IsResource = true };
                }
                else if (file.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && file is IArchiveBinaryFile inner)
                {
                    using var stream = inner.GetStream();
                    using var nested = RageArchiveWrapper7.Open(stream, inner.Name, leaveOpen:true);
                    Scan(nested.Root, "", depth + 1);
                }
            }
            foreach (var child in dir.GetDirectories()) Scan(child, child.Name, depth + 1);
        }
        void ScanRpf(string filename, string archiveName)
        {
            using var stream = File.OpenRead(filename);
            using var archive = RageArchiveWrapper7.Open(stream, archiveName, leaveOpen:true);
            Scan(archive.Root, "", 0);
        }
        if (ext.Equals(".rpf", StringComparison.OrdinalIgnoreCase)) ScanRpf(input, Path.GetFileName(input));
        else
        {
            using var zip = ZipFile.OpenRead(input);
            var entries = zip.Entries.Where(x => x.FullName.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.FullName, StringComparer.OrdinalIgnoreCase).ToList();
            if (entries.Count == 0 || entries.Count > 64 || entries.Sum(x => x.Length) > MaxArchive) throw new InvalidDataException("В ZIP не найден подходящий RPF или архив слишком большой.");
            foreach (var entry in entries)
            {
                string temp = Path.Combine(Path.GetTempPath(), "mg-local-armor-" + Guid.NewGuid().ToString("N") + ".rpf");
                try { using (var source = entry.Open()) using (var dest = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) source.CopyTo(dest); ScanRpf(temp, Path.GetFileName(entry.FullName)); }
                finally { try { File.Delete(temp); } catch { } }
            }
        }
        if (folders.Count == 0 || !folders.Values.Any(g => g.Keys.Any(x => x.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))))
            throw new InvalidDataException("В файле не найдены модели брони task_*.ydd.");
        var final = folders.ToDictionary(x => x.Key, x => (IList<SyntheticArmorRpfBuilder.FileEntry>)x.Value.Values.ToList(), StringComparer.OrdinalIgnoreCase);
        if (!SyntheticArmorRpfBuilder.BuildMulti(output, final)) throw new InvalidDataException("Не удалось собрать архив брони.");
        return (final.Sum(x => x.Value.Count), final.Count);
    }
}
