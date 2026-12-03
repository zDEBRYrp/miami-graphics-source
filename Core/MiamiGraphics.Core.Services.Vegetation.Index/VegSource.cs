using System;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.Vegetation.Index;

public sealed class VegSource
{
	private string? _identity;

	public required string Name { get; init; }

	public required string ArchivePath { get; init; }

	public required string InnerPath { get; init; }

	public required VegLayer Layer { get; init; }

	public string Origin { get; init; } = "";

	public long Rank { get; init; }

	public long At { get; init; }

	public long Size { get; init; }

	public bool Resource { get; init; }

	public uint SystemFlags { get; init; }

	public uint GraphicsFlags { get; init; }

	public string ArchiveStamp { get; init; } = "";

	internal VegetationGameIndex? Owner { get; set; }

	public bool StampIdentity
	{
		get
		{
			VegLayer layer = Layer;
			if ((layer == VegLayer.Base || layer == VegLayer.Dlc) ? true : false)
			{
				return !IsUpdateArchive;
			}
			return false;
		}
	}

	public bool IsUpdateArchive => string.Equals(ArchivePath, "update/update.rpf", StringComparison.OrdinalIgnoreCase);

	public string Identity
	{
		get
		{
			if (_identity != null)
			{
				return _identity;
			}
			if (StampIdentity)
			{
				return _identity = $"{ArchivePath}:{InnerPath}@{ArchiveStamp}";
			}
			VegetationGameIndex vegetationGameIndex = Owner ?? throw new InvalidOperationException(Name + ": отпечаток без индекса не посчитать.");
			return _identity = "sha:" + vegetationGameIndex.Sha256Of(this);
		}
	}

	public bool IdentityKnown
	{
		get
		{
			if (_identity == null)
			{
				return StampIdentity;
			}
			return true;
		}
	}

	internal string? KnownIdentity => _identity;

	public string Address => ArchivePath + ":" + InnerPath;

	public string InventoryAddress => (IsUpdateArchive ? "update" : ArchivePath) + ":" + InnerPath;

	public long UncompressedSize
	{
		get
		{
			if (!Resource)
			{
				return 0L;
			}
			return (long)RpfResourceFileEntry.GetSizeFromFlags(SystemFlags) + (long)RpfResourceFileEntry.GetSizeFromFlags(GraphicsFlags);
		}
	}

	internal void SetIdentity(string? identity)
	{
		if (!string.IsNullOrEmpty(identity))
		{
			_identity = identity;
		}
	}

	public override string ToString()
	{
		return $"{Name} ← {Layer} {Address}";
	}
}
