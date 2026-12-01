using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Clothing;

public sealed class ClothingWork
{
	public string Id { get; set; }

	public string Name { get; set; }

	public ClothingTarget Target { get; set; }

	public string Source { get; set; }

	public string SourceLabel { get; set; }

	public string SharedFrom { get; set; }

	public bool HasModel { get; set; }

	public List<ClothingWorkTexture> Textures { get; set; } = new List<ClothingWorkTexture>();

	public bool FillAllLetters { get; set; }

	public ClothingTarget SourceItem { get; set; }

	public Dictionary<string, string> ColourMap { get; set; }

	public DateTime ColoursAt { get; set; }

	public List<ClothingWorkVariant> Variants { get; set; }

	public List<ClothingWorkPart> Parts { get; set; }

	public bool TorsoFit { get; set; }

	public ClothingTorsoFit.ArmSkinLayout ArmSkin { get; set; }

	public bool ArmsFit { get; set; }

	public bool ArmsHands { get; set; }

	public bool ArmsUnder { get; set; }

	public bool ArmsFollow { get; set; }

	public bool ArmsLod { get; set; }

	public bool LodShape { get; set; }

	public bool BodyFlat { get; set; }

	public bool ArmsCovered { get; set; }

	public bool ArmsOwnTorso { get; set; }

	public bool NoArms { get; set; }

	public bool TopGloves { get; set; }

	public bool Painted { get; set; }

	public bool Installed { get; set; }

	public bool Removed { get; set; }

	public DateTime CreatedAt { get; set; }

	public DateTime UpdatedAt { get; set; }
}
