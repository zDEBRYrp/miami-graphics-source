using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.SvoyRedux;

public sealed class SvoyComposeReport
{
	public int Files { get; set; }

	public int Whole { get; set; }

	public int Merged { get; set; }

	public int Deleted { get; set; }

	public List<string> Applied { get; set; } = new List<string>();

	public List<SvoyComposeIssue> Partial { get; set; } = new List<SvoyComposeIssue>();

	public List<SvoyComposeIssue> Skipped { get; set; } = new List<SvoyComposeIssue>();

	public List<string> DonorsUsed { get; set; } = new List<string>();

	public List<string> Warnings { get; set; } = new List<string>();

	public List<SvoyComposeIssue> Extra { get; set; } = new List<SvoyComposeIssue>();
}
