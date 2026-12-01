using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed class BillboardGameReader : IDisposable
{
	private sealed class Outer
	{
		public readonly object Lock = new object();

		public RageArchiveWrapper7? Archive;

		public bool Missing;

		public readonly Dictionary<string, RageArchiveWrapper7> Nested = new Dictionary<string, RageArchiveWrapper7>(StringComparer.OrdinalIgnoreCase);
	}

	private static readonly Regex BaseArchive = new Regex("^x64[a-z]{0,2}\\.rpf$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex DlcArchive = new Regex("^update/x64/dlcpacks/[^/:\\\\]+/dlc\\.rpf$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private const string UpdateArchive = "update/update.rpf";

	private readonly Dictionary<string, Outer> _outers = new Dictionary<string, Outer>(StringComparer.OrdinalIgnoreCase);

	private readonly object _outersLock = new object();

	private readonly object _updateLock = new object();

	private readonly ConcurrentDictionary<string, string> _identities = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private bool _disposed;

	public string GtaRoot { get; }

	public BillboardBaseResolver? Resolver { get; }

	public BillboardGameReader(string gtaRoot, BillboardBaseResolver? resolver = null)
	{
		GtaRoot = gtaRoot ?? throw new ArgumentNullException("gtaRoot");
		Resolver = resolver;
	}

	public static bool TryParseAt(string at, out string archivePath, out string[] inner)
	{
		archivePath = "";
		inner = Array.Empty<string>();
		if (string.IsNullOrWhiteSpace(at))
		{
			return false;
		}
		int num = at.IndexOf(':');
		if (num <= 0 || num == at.Length - 1)
		{
			return false;
		}
		string text = at.Substring(0, num).Replace('\\', '/').Trim();
		string text2 = at.Substring(num + 1).Replace('\\', '/').Trim('/');
		if (text.Equals("update", StringComparison.OrdinalIgnoreCase) || text.Equals("update/update.rpf", StringComparison.OrdinalIgnoreCase))
		{
			archivePath = "update/update.rpf";
		}
		else
		{
			if (!BaseArchive.IsMatch(text) && !DlcArchive.IsMatch(text))
			{
				return false;
			}
			archivePath = text.ToLowerInvariant();
		}
		string[] array = text2.Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0 || array.Any((string p) => p == "." || p == ".."))
		{
			archivePath = "";
			return false;
		}
		inner = array;
		return true;
	}

	private static bool IsUpdate(string archivePath)
	{
		return archivePath.Equals("update/update.rpf", StringComparison.OrdinalIgnoreCase);
	}

	private string FullPath(string archivePath)
	{
		return Path.Combine(GtaRoot, archivePath.Replace('/', Path.DirectorySeparatorChar));
	}

	public byte[]? ReadAt(string at)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		if (!TryParseAt(at, out string archivePath, out string[] inner))
		{
			return null;
		}
		if (IsUpdate(archivePath))
		{
			string text = FullPath(archivePath);
			if (!File.Exists(text))
			{
				return null;
			}
			lock (_updateLock)
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(text);
				return BillboardArchiveNav.Read(rageArchiveWrapper.Root, inner, null);
			}
		}
		Outer outer = OuterOf(archivePath);
		lock (outer.Lock)
		{
			if (_disposed)
			{
				throw new ObjectDisposedException("BillboardGameReader");
			}
			if (outer.Missing)
			{
				return null;
			}
			if (outer.Archive == null)
			{
				string text2 = FullPath(archivePath);
				if (!File.Exists(text2))
				{
					outer.Missing = true;
					return null;
				}
				outer.Archive = RageArchiveWrapper7.OpenRead(text2);
			}
			if (outer.Nested.Count > 96)
			{
				ClearNested(outer);
			}
			return BillboardArchiveNav.Read(outer.Archive.Root, inner, outer.Nested);
		}
	}

	private Outer OuterOf(string archivePath)
	{
		lock (_outersLock)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);
			if (!_outers.TryGetValue(archivePath, out Outer value))
			{
				value = (_outers[archivePath] = new Outer());
			}
			return value;
		}
	}

	public BillboardSource? ReadEffective(string fileName, string at)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		BillboardCandidate billboardCandidate = Resolver?.Find(fileName);
		if ((object)billboardCandidate != null)
		{
			byte[] bytes = ReadLive(Resolver, billboardCandidate);
			string text = "sha:" + Sha256(bytes);
			_identities[Key(fileName, at)] = text;
			return new BillboardSource(bytes, OriginOf(billboardCandidate, at), text);
		}
		byte[] array = ReadAt(at);
		if (array == null)
		{
			return null;
		}
		return new BillboardSource(array, "game", IdentityFor(fileName, at, array));
	}

	public string IdentityOf(string fileName, string at)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		string key = Key(fileName, at);
		if (_identities.TryGetValue(key, out string value))
		{
			return value;
		}
		BillboardCandidate billboardCandidate = Resolver?.Find(fileName);
		if ((object)billboardCandidate != null)
		{
			return _identities[key] = "sha:" + Sha256(ReadLive(Resolver, billboardCandidate));
		}
		if (TryParseAt(at, out string archivePath, out string[] _) && !IsUpdate(archivePath))
		{
			return _identities[key] = StampIdentity(at, archivePath);
		}
		byte[] array = ReadAt(at);
		return _identities[key] = ((array == null) ? ("missing:" + at.ToLowerInvariant()) : ("sha:" + Sha256(array)));
	}

	private static byte[] ReadLive(BillboardBaseResolver resolver, BillboardCandidate c)
	{
		return resolver.Read(c) ?? throw new InvalidDataException(c.Path + ": записи нет в update.rpf, хотя она есть в индексе действующей основы. Основу надо построить заново.");
	}

	private string IdentityFor(string fileName, string at, byte[] bytes)
	{
		string key = Key(fileName, at);
		if (_identities.TryGetValue(key, out string value))
		{
			return value;
		}
		string text = ((TryParseAt(at, out string archivePath, out string[] _) && !IsUpdate(archivePath)) ? StampIdentity(at, archivePath) : ("sha:" + Sha256(bytes)));
		return _identities[key] = text;
	}

	private string StampIdentity(string at, string archivePath)
	{
		FileInfo fileInfo = new FileInfo(FullPath(archivePath));
		if (!fileInfo.Exists)
		{
			return "missing:" + at.ToLowerInvariant();
		}
		return $"at:{at.ToLowerInvariant()}|{fileInfo.Length}|{fileInfo.LastWriteTimeUtc.Ticks}";
	}

	private static string Key(string fileName, string at)
	{
		return (fileName ?? "").ToLowerInvariant() + "|" + (at ?? "").ToLowerInvariant();
	}

	internal static string OriginOf(BillboardCandidate c, string at)
	{
		string text = c.Path.Replace('\\', '/');
		string[] array = text.Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length >= 2 && array[0].Equals("miami_mapping", StringComparison.OrdinalIgnoreCase))
		{
			return "mapping:" + Path.GetFileNameWithoutExtension(array[1]).ToLowerInvariant();
		}
		if (array.Length >= 3 && text.StartsWith("@miami_mapping/", StringComparison.OrdinalIgnoreCase))
		{
			return "mapping:" + Path.GetFileNameWithoutExtension(array[2]).ToLowerInvariant();
		}
		if (array.Length >= 3 && text.StartsWith("@miami_majestic/", StringComparison.OrdinalIgnoreCase))
		{
			return "majestic:" + Path.GetFileNameWithoutExtension(array[2]).ToLowerInvariant();
		}
		if (TryParseAt(at, out string archivePath, out string[] inner) && IsUpdate(archivePath) && string.Equals(string.Join('/', inner), text.Trim('/'), StringComparison.OrdinalIgnoreCase))
		{
			return "update";
		}
		return "redux";
	}

	internal static string Sha256(byte[] bytes)
	{
		return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
	}

	private static void ClearNested(Outer o)
	{
		foreach (RageArchiveWrapper7 value in o.Nested.Values)
		{
			try
			{
				value.Dispose();
			}
			catch
			{
			}
		}
		o.Nested.Clear();
	}

	public void Dispose()
	{
		List<Outer> list;
		lock (_outersLock)
		{
			if (_disposed)
			{
				return;
			}
			_disposed = true;
			list = _outers.Values.ToList();
			_outers.Clear();
		}
		foreach (Outer item in list)
		{
			lock (item.Lock)
			{
				ClearNested(item);
				try
				{
					item.Archive?.Dispose();
				}
				catch
				{
				}
				item.Archive = null;
			}
		}
	}
}
