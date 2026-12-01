namespace MiamiGraphics.Bridge;

public sealed record OverlayDetectDto(bool ForeignZalazy, bool ForeignGreenZone, bool ForeignBackpack = false, bool ForeignProstrel = false, bool ReduxZalazy = false, bool ReduxGreenZone = false, bool ReduxProstrel = false, bool ForeignMcl = false, bool ReduxMcl = false, bool ReduxBackpack = false, bool ReduxZapretki = false, bool ForeignZapretki = false);
