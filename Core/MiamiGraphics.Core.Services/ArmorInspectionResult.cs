using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class ArmorInspectionResult
{
	public string DlcRpfPath { get; set; }

	public List<ArmorCandidateReport> Candidates { get; set; } = new List<ArmorCandidateReport>();

	public List<string> Warnings { get; set; } = new List<string>();

	public string ErrorMessage { get; set; }
}
