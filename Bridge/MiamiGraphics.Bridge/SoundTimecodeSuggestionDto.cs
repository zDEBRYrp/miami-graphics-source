using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record SoundTimecodeSuggestionDto(double T, double Start, double End, int Shots, int IntervalMs, string? WeaponKey, string? Mode, double Score, List<SoundTimecodeCandidateDto> Candidates);
