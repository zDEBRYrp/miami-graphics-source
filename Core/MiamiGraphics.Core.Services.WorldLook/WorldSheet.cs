using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.WorldLook;

public sealed record WorldSheet(string Name, long Offset, int Length, int Width, int Height, int Levels, TextureFormat Format, Texture Texture);
