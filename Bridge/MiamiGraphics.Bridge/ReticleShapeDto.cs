namespace MiamiGraphics.Bridge;

public sealed record ReticleShapeDto(bool ArmTop = true, bool ArmRight = true, bool ArmBottom = true, bool ArmLeft = true, string? DotShape = "circle", int RingSegments = 1, double RingGap = 12.0, double RingRotation = 0.0, bool Corners = false, double CornerSize = 10.0, double CornerLength = 5.0, bool Chevron = false, double ChevronSize = 8.0, double ChevronAngle = 40.0, double ChevronOffset = 4.0, string? Frame = "none", double FrameSize = 10.0, double Rotation = 0.0, string? OutlineColor = null, int? OutlineOpacity = null);
