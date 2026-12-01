using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;
using MiamiGraphics.Core.Services.Mapping;

namespace MiamiGraphics.Core.Services.Interiors;

public static class InteriorLights
{
	public sealed class Lamp
	{
		public string A { get; set; } = "";

		public float[] P { get; set; } = new float[3];

		public float[] D { get; set; } = new float[3];

		public int[] C { get; set; } = new int[3];

		public float I { get; set; }

		public float R { get; set; }

		public float E { get; set; }

		public string T { get; set; } = "point";

		public float Cone { get; set; }
	}

	private static LightAttributes[]? LightsOf(byte[] bytes, bool ydr, out Func<byte[]> save)
	{
		if (ydr)
		{
			YdrFile y = new YdrFile();
			y.Load(bytes);
			save = () => y.Save();
			return y.Drawable?.LightAttributes?.data_items;
		}
		YftFile f = new YftFile();
		f.Load(bytes);
		save = () => f.Save();
		return f.Fragment?.LightAttributes?.data_items;
	}

	private static string? ModelFile(ArenaBase b, string arch)
	{
		if (!b.Has(arch + ".ydr"))
		{
			if (!b.Has(arch + ".yft"))
			{
				return null;
			}
			return arch + ".yft";
		}
		return arch + ".ydr";
	}

	public static List<Lamp> Collect(ArenaBase b, string mloName, int max = 96, Func<string, bool>? own = null)
	{
		List<Lamp> list = new List<Lamp>();
		ArenaMlo arenaMlo = b.Mlos.FirstOrDefault((ArenaMlo m) => m.Placed && m.Name.Equals(mloName, StringComparison.OrdinalIgnoreCase));
		if (arenaMlo == null)
		{
			return list;
		}
		Dictionary<string, LightAttributes[]> dictionary = new Dictionary<string, LightAttributes[]>(StringComparer.OrdinalIgnoreCase);
		foreach (ArenaEntity item in arenaMlo.Entities.Where((ArenaEntity e) => e.EntitySet == null))
		{
			if (list.Count >= max)
			{
				break;
			}
			if (!dictionary.TryGetValue(item.Archetype, out var value))
			{
				value = null;
				string text = ModelFile(b, item.Archetype);
				if (text != null && own != null && !own(text))
				{
					text = null;
				}
				if (text != null)
				{
					byte[] array = b.Read(text);
					if (array != null)
					{
						try
						{
							value = LightsOf(array, text.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase), out Func<byte[]> _);
						}
						catch
						{
							value = null;
						}
					}
				}
				dictionary[item.Archetype] = value;
			}
			if (value == null)
			{
				continue;
			}
			LightAttributes[] array2 = value;
			foreach (LightAttributes lightAttributes in array2)
			{
				if (list.Count >= max)
				{
					break;
				}
				Vector3 value2 = new Vector3(lightAttributes.Position.X, lightAttributes.Position.Y, lightAttributes.Position.Z) * item.Scale;
				Vector3 vector = item.Position + Vector3.Transform(value2, item.Orientation);
				Vector3 vector2 = Vector3.Transform(new Vector3(lightAttributes.Direction.X, lightAttributes.Direction.Y, lightAttributes.Direction.Z), item.Orientation);
				List<Lamp> list2 = list;
				Lamp lamp = new Lamp();
				lamp.A = item.Archetype;
				lamp.P = new float[3] { vector.X, vector.Y, vector.Z };
				lamp.D = new float[3] { vector2.X, vector2.Y, vector2.Z };
				lamp.C = new int[3] { lightAttributes.ColorR, lightAttributes.ColorG, lightAttributes.ColorB };
				lamp.I = lightAttributes.Intensity;
				lamp.R = lightAttributes.Falloff;
				lamp.E = lightAttributes.FalloffExponent;
				Lamp lamp2 = lamp;
				lamp2.T = lightAttributes.Type switch
				{
					LightType.Spot => "spot", 
					LightType.Capsule => "capsule", 
					_ => "point", 
				};
				lamp.Cone = lightAttributes.ConeOuterAngle;
				list2.Add(lamp);
			}
		}
		return list;
	}

	public static LampRecipe RecipeOf(InteriorLight light)
	{
		return new LampRecipe
		{
			Color = light.Color,
			Intensity = light.Intensity,
			Range = light.Range,
			Off = light.Off
		};
	}

	public static int Apply(ArenaBase b, string mloName, InteriorLight light, string outDir, ArenaBuilder.Report rep, HashSet<string>? tuned = null, Func<string, bool>? own = null)
	{
		if (!light.Touches)
		{
			return 0;
		}
		ArenaMlo arenaMlo = b.Mlos.FirstOrDefault((ArenaMlo m) => m.Placed && m.Name.Equals(mloName, StringComparison.OrdinalIgnoreCase));
		if (arenaMlo == null)
		{
			rep.Warnings.Add("нет интерьера " + mloName + " - свет не поправить");
			return 0;
		}
		LampRecipe r = RecipeOf(light);
		int num = 0;
		foreach (string item in arenaMlo.Entities.Select((ArenaEntity e) => e.Archetype).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			string text = ModelFile(b, item);
			if (text == null || (tuned != null && tuned.Contains(text)) || (own != null && !own(text)))
			{
				continue;
			}
			string path = Path.Combine(outDir, text);
			byte[] array = (File.Exists(path) ? File.ReadAllBytes(path) : b.Read(text));
			if (array == null)
			{
				continue;
			}
			try
			{
				LightAttributes[] array2 = LightsOf(array, text.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase), out Func<byte[]> save);
				if (array2 != null && array2.Length != 0)
				{
					LightAttributes[] array3 = array2;
					for (int num2 = 0; num2 < array3.Length; num2++)
					{
						LampTune.Apply(array3[num2], item, r);
					}
					File.WriteAllBytes(path, save());
					tuned?.Add(text);
					if (!rep.Files.Contains(text, StringComparer.OrdinalIgnoreCase))
					{
						rep.Files.Add(text);
					}
					num += array2.Length;
				}
			}
			catch (Exception ex)
			{
				rep.Warnings.Add("свет " + item + ": " + ex.Message);
			}
		}
		return num;
	}
}
