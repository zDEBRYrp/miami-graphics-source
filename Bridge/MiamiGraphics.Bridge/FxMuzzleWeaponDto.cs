using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FxMuzzleWeaponDto(string FlashFx, string FlashFxAlt, double AltChance, string FlashFxFp, string SmokeFx, string SmokeFxFp, string ShellFx, string ShellFxFp, double Scale, bool LightOn, IReadOnlyList<double> LightMin, IReadOnlyList<double> LightMax, IReadOnlyList<double> LightIntensity, IReadOnlyList<double> LightRange, double SmokeMin, double SmokeInc, double SmokeDec, bool Ours);
