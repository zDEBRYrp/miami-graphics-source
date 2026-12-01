namespace MiamiGraphics.Bridge;

public sealed record MarkerHarvestScanDto(MarkerHarvestCandidateDto[] Candidates, int Scanned, string[] Errors);
