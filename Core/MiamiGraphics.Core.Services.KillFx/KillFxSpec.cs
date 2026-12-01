namespace MiamiGraphics.Core.Services.KillFx;

public sealed record KillFxSpec(string Look = "grad_top", double R = 1.0, double G = 0.25, double B = 0.25, double Reach = 0.41, double Strength = 1.0, double Desaturation = 0.0, double Vignette = 0.0, string Lens = "off");
