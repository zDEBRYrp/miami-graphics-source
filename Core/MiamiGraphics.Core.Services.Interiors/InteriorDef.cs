using System;
using System.Linq;
using System.Numerics;
using MiamiGraphics.Core.Services.Mapping;

namespace MiamiGraphics.Core.Services.Interiors;

public sealed class InteriorDef
{
	public string Id { get; set; } = "";

	public string Mlo { get; set; } = "";

	public string Ytyp { get; set; } = "";

	public string Category { get; set; } = "stores";

	public Vector3 Preview { get; set; }

	public float Radius { get; set; } = 28f;

	public int Places { get; set; }

	public string[] Featured { get; set; } = Array.Empty<string>();

	public string? Pack { get; set; }

	public string PackId => Pack ?? Id;

	public string PlaceKey => "interior_" + PackId;

	public MappingLocation ToLocation()
	{
		return new MappingLocation
		{
			Id = "interior_" + Id,
			ShipKey = "interior_" + Id,
			View = "interior",
			Mlo = Mlo,
			Signature = InteriorCatalog.OwnFile,
			Sites = new MappingSite[1]
			{
				new MappingSite
				{
					Id = Id,
					Center = Preview,
					Radius = Radius,
					OverlayRadius = Radius
				}
			},
			ExtraArchetypes = InteriorCatalog.Props.Select((InteriorProp p) => p.Archetype).ToArray()
		};
	}
}
