using System;
using System.Linq;
using System.Numerics;
using MiamiGraphics.Core.Services.Mapping;

namespace MiamiGraphics.Core.Services.Interiors;

public sealed class InteriorDef
{
	public string Id { get; init; } = "";

	public string Mlo { get; init; } = "";

	public string Ytyp { get; init; } = "";

	public string Category { get; init; } = "stores";

	public Vector3 Preview { get; init; }

	public float Radius { get; init; } = 28f;

	public int Places { get; init; }

	public string[] Featured { get; init; } = Array.Empty<string>();

	public string? Pack { get; init; }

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
