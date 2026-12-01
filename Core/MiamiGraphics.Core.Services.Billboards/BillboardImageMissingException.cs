using System;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed class BillboardImageMissingException : ArgumentException
{
	public const string Code = "image_missing";

	public string AssetId { get; }

	public BillboardImageMissingException(string assetId)
		: base("image_missing: " + assetId)
	{
		AssetId = assetId;
	}
}
