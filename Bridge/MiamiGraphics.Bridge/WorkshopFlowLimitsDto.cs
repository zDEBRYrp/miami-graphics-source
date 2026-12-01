using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record WorkshopFlowLimitsDto(int StandardMaxPerGun, Dictionary<string, int> StandardUsedPerGun, int PackBaseUsed, int PackBaseMax, int OwnPackUsed, int OwnPackMax, int OwnPackGunCap);
