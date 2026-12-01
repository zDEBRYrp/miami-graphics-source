using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class ArmorCandidateReport
{
	public string YddInternalPath { get; set; }

	public string YddName { get; set; }

	public string DrawableInternalName { get; set; }

	public string ParseError { get; set; }

	public List<SamplerExpectation> SamplerExpectations { get; set; } = new List<SamplerExpectation>();

	public List<YtdReport> CandidateYtds { get; set; } = new List<YtdReport>();

	public List<string> MissingExpectedDiffuses { get; set; } = new List<string>();

	public bool HasNameMismatch { get; set; }

	public TextureRenameSuggestion SuggestedRename { get; set; }

	public string PreviewGlbPath { get; set; }
}
