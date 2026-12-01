using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaRecipe
{
	private static readonly JsonSerializerOptions Opts = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true
	};

	[JsonPropertyName("v")]
	public int V { get; set; } = 1;

	[JsonPropertyName("textures")]
	public Dictionary<string, ArenaTexEdit> Textures { get; set; } = new Dictionary<string, ArenaTexEdit>(StringComparer.OrdinalIgnoreCase);

	[JsonPropertyName("palettes")]
	public Dictionary<string, Dictionary<string, string>> Palettes { get; set; } = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

	[JsonPropertyName("hidden")]
	public List<string> Hidden { get; set; } = new List<string>();

	[JsonPropertyName("texts")]
	public Dictionary<string, ArenaTextEdit>? Texts { get; set; }

	[JsonPropertyName("uvFix")]
	public Dictionary<string, List<double[]>>? UvFix { get; set; }

	[JsonPropertyName("hiddenParts")]
	public Dictionary<string, List<double[]>>? HiddenParts { get; set; }

	[JsonPropertyName("uvPlanar")]
	public List<string>? UvPlanar { get; set; }

	[JsonPropertyName("atlasSplit")]
	public Dictionary<string, ArenaAtlasSplit>? AtlasSplit { get; set; }

	[JsonPropertyName("clones")]
	public List<ArenaClone>? Clones { get; set; }

	[JsonPropertyName("removed")]
	public List<string>? Removed { get; set; }

	[JsonPropertyName("objects")]
	public List<ArenaObjectEdit>? Objects { get; set; }

	[JsonPropertyName("replace")]
	public List<ArenaReplace>? Replace { get; set; }

	[JsonPropertyName("add")]
	public List<ArenaAdd>? Add { get; set; }

	[JsonPropertyName("copies")]
	public List<ArenaCopy>? Copies { get; set; }

	[JsonPropertyName("moves")]
	public List<ArenaMove>? Moves { get; set; }

	[JsonPropertyName("stickers")]
	public List<ArenaSticker>? Stickers { get; set; }

	[JsonPropertyName("lampsOff")]
	public bool? LampsOff { get; set; }

	[JsonPropertyName("facade")]
	public ArenaFacade? Facade { get; set; }

	[JsonPropertyName("signLetters")]
	public Dictionary<string, ArenaSignLetters>? SignLetters { get; set; }

	[JsonPropertyName("keepTex")]
	public Dictionary<string, List<string>>? KeepTex { get; set; }

	[JsonPropertyName("atm")]
	public ArenaAtmLook? Atm { get; set; }

	public bool IsEmpty
	{
		get
		{
			if (Textures.Count == 0 && Hidden.Count == 0 && Palettes.Values.All((Dictionary<string, string> p) => p.Count == 0) && (Texts == null || Texts.Count == 0) && (Removed == null || Removed.Count == 0) && (Objects == null || Objects.Count == 0) && (Replace == null || Replace.Count == 0) && (Add == null || Add.Count == 0) && (Copies == null || Copies.Count == 0) && (Moves == null || Moves.Count == 0) && (Stickers == null || Stickers.Count == 0) && LampsOff != true && Facade?.Sign == null && Facade?.Letters == null && (SignLetters == null || SignLetters.Count == 0))
			{
				ArenaAtmLook? atm = Atm;
				if (atm == null)
				{
					return true;
				}
				return !atm.ChangesGlow;
			}
			return false;
		}
	}

	internal ArenaRecipe WithTextures(Dictionary<string, ArenaTexEdit> textures)
	{
		ArenaRecipe arenaRecipe = (ArenaRecipe)MemberwiseClone();
		arenaRecipe.Textures = textures;
		return arenaRecipe;
	}

	public static ArenaRecipe Parse(string json)
	{
		ArenaRecipe arenaRecipe = JsonSerializer.Deserialize<ArenaRecipe>(json, Opts) ?? new ArenaRecipe();
		arenaRecipe.Textures = IgnoreCase(arenaRecipe.Textures ?? new Dictionary<string, ArenaTexEdit>());
		arenaRecipe.Palettes = IgnoreCase((arenaRecipe.Palettes ?? new Dictionary<string, Dictionary<string, string>>()).ToDictionary((KeyValuePair<string, Dictionary<string, string>> kv) => kv.Key, (KeyValuePair<string, Dictionary<string, string>> kv) => kv.Value ?? new Dictionary<string, string>()));
		ArenaRecipe arenaRecipe2 = arenaRecipe;
		if (arenaRecipe2.Hidden == null)
		{
			List<string> list = (arenaRecipe2.Hidden = new List<string>());
		}
		if (arenaRecipe.Texts != null)
		{
			arenaRecipe.Texts = IgnoreCase(arenaRecipe.Texts);
		}
		if (arenaRecipe.KeepTex != null)
		{
			arenaRecipe.KeepTex = IgnoreCase(arenaRecipe.KeepTex);
		}
		return arenaRecipe;
	}

	private static Dictionary<string, T> IgnoreCase<T>(Dictionary<string, T> src)
	{
		Dictionary<string, T> dictionary = new Dictionary<string, T>(src.Count, StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, T> item in src)
		{
			dictionary[item.Key] = item.Value;
		}
		return dictionary;
	}

	public string ToJson()
	{
		return JsonSerializer.Serialize(this);
	}

	public IEnumerable<string> ImageIds()
	{
		return (from id in (from t in Textures.Values.Where((ArenaTexEdit t) =>
				{
					string mode = t.Mode;
					return ((mode == "image" || mode == "video") ? true : false) && !string.IsNullOrEmpty(t.Image);
				})
				select t.Image).Concat((Objects ?? new List<ArenaObjectEdit>()).SelectMany((ArenaObjectEdit o) => o.Parts.Values).SelectMany((ArenaPartEdit p) => new string[1] { p.Image }.Concat((p.Layers ?? new List<ArenaPartLayer>()).Select((ArenaPartLayer l) => l.Image)))).Concat((Replace ?? new List<ArenaReplace>()).SelectMany((ArenaReplace r) => new string[1] { r.Mesh }.Concat(from t in r.Textures.Concat(r.SrcTextures ?? new List<string>())
				select (t)))).Concat((Add ?? new List<ArenaAdd>()).SelectMany((ArenaAdd a) => new string[1] { a.Mesh }.Concat(from t in a.Textures.Concat(a.SrcTextures ?? new List<string>())
				select (t))))
				.Concat((Stickers ?? new List<ArenaSticker>()).SelectMany((ArenaSticker s) => new string[6]
				{
					s.Image,
					s.Src,
					s.Mesh,
					s.Base,
					s.Frame?.Mesh,
					s.Frame?.Tex
				}))
				.Concat(new string[4]
				{
					Facade?.Sign?.Mesh,
					Facade?.Sign?.Mesh2,
					Facade?.Letters?.Mesh,
					Facade?.Letters?.Posts
				})
				.Concat((SignLetters ?? new Dictionary<string, ArenaSignLetters>()).Values.SelectMany((ArenaSignLetters l) => (l.Parts ?? new List<ArenaSignPart>()).Select((ArenaSignPart p) => p.Geo)))
			where !string.IsNullOrEmpty(id)
			select (id)).Distinct();
	}

	public List<ArenaAdd> StickerAdds()
	{
		List<ArenaAdd> list = new List<ArenaAdd>();
		Dictionary<string, ArenaAdd> dictionary = new Dictionary<string, ArenaAdd>(StringComparer.Ordinal);
		foreach (ArenaSticker item in (Stickers ?? new List<ArenaSticker>()).Where((ArenaSticker s) =>
		{
			if (!string.IsNullOrEmpty(s.Mesh) && !string.IsNullOrEmpty(s.Image))
			{
				double[] at = s.At;
				if (at != null && at.Length == 3)
				{
					return string.IsNullOrEmpty(s.Host);
				}
			}
			return false;
		}).Take(80))
		{
			double[] n = item.N;
			double[] probe = ((n == null || n.Length != 3) ? null : new double[3]
			{
				item.At[0] + item.N[0] * 0.3,
				item.At[1] + item.N[1] * 0.3,
				item.At[2] + item.N[2] * 0.3
			});
			ArenaAdd arenaAdd = new ArenaAdd
			{
				Id = item.Id,
				Name = item.Name,
				Label = ((!(item.Kind == "text")) ? item.Name : item.Text?.Text),
				Mesh = item.Mesh,
				Textures = new List<string> { item.Image },
				At = item.At,
				Decal = true,
				Probe = probe
			};
			if (!string.IsNullOrEmpty(item.Stack) && item.Stack != item.Id && dictionary.TryGetValue(item.Stack, out var value))
			{
				arenaAdd.At = new double[3]
				{
					item.At[0] - value.At[0],
					item.At[1] - value.At[1],
					item.At[2] - value.At[2]
				};
				arenaAdd.Probe = null;
				ArenaAdd arenaAdd2 = value;
				(arenaAdd2.Layers ?? (arenaAdd2.Layers = new List<ArenaAdd>())).Add(arenaAdd);
			}
			else
			{
				list.Add(arenaAdd);
				dictionary[item.Id] = arenaAdd;
			}
			ArenaStickerFrame frame = item.Frame;
			if (frame == null)
			{
				continue;
			}
			string mesh = frame.Mesh;
			if (mesh != null && mesh.Length > 0)
			{
				string tex = frame.Tex;
				if (tex != null && tex.Length > 0)
				{
					list.Add(new ArenaAdd
					{
						Id = item.Id + "_f",
						Name = item.Name + "_f",
						Label = item.Name + " (рамка)",
						Mesh = mesh,
						Textures = new List<string> { tex },
						At = item.At,
						Probe = probe
					});
				}
			}
		}
		return list;
	}
}
