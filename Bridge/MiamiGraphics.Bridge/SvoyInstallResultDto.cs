using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record SvoyInstallResultDto(bool Success, string? ErrorMessage, string? ErrorKey, string? ReduxId, string? Name, List<string> Applied, List<SvoyComposeIssueDto> Partial, List<SvoyComposeIssueDto> Skipped, List<string> Warnings, List<string> DonorsUsed, List<SvoyComposeIssueDto> Extra)
{
	public List<string> Layered { get; init; } = new List<string>();

	public List<SvoyComposeIssueDto> LayerIssues { get; init; } = new List<SvoyComposeIssueDto>();
}
