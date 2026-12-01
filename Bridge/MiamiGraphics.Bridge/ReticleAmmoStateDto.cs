namespace MiamiGraphics.Bridge;

public sealed record ReticleAmmoStateDto(ReticleAmmoPartDto? Want, ReticleAmmoPartDto? Installed, int Copies, int WithAmmo, bool GameRunning);
