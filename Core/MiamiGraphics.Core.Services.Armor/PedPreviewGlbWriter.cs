using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using MiamiGraphics.Core.Gunsmith;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public static class PedPreviewGlbWriter
{
	private sealed record Refs(string? Diffuse, string? Palette, string? Normal, float Emissive, string? Spec = null);

	private sealed class GlbBuilder
	{
		private readonly MemoryStream _bin = new MemoryStream();

		private readonly JsonArray _views = new JsonArray();

		private readonly JsonArray _accessors = new JsonArray();

		private readonly JsonArray _images = new JsonArray();

		private readonly JsonArray _textures = new JsonArray();

		private readonly JsonArray _materials = new JsonArray();

		private readonly JsonArray _meshes = new JsonArray();

		private readonly JsonArray _nodes = new JsonArray();

		private readonly JsonArray _skins = new JsonArray();

		private readonly JsonArray _animations = new JsonArray();

		private readonly List<int> _scene = new List<int>();

		private bool _emissiveStrength;

		private int View(byte[] data, int? target)
		{
			while (_bin.Length % 4 != 0L)
			{
				_bin.WriteByte(0);
			}
			long length = _bin.Length;
			_bin.Write(data);
			JsonObject jsonObject = new JsonObject
			{
				["buffer"] = 0,
				["byteOffset"] = length,
				["byteLength"] = data.Length
			};
			if (target.HasValue)
			{
				jsonObject["target"] = target.Value;
			}
			_views.Add(jsonObject);
			return _views.Count - 1;
		}

		private static byte[] F(float[] f)
		{
			byte[] array = new byte[f.Length * 4];
			Buffer.BlockCopy(f, 0, array, 0, array.Length);
			return array;
		}

		public int AddImage(byte[] png)
		{
			int num = View(png, null);
			_images.Add(new JsonObject
			{
				["bufferView"] = num,
				["mimeType"] = "image/png"
			});
			_textures.Add(new JsonObject
			{
				["source"] = _images.Count - 1,
				["sampler"] = 0
			});
			return _textures.Count - 1;
		}

		public int AddMaterial(string name, int tex, float[]? tint, string alpha, bool doubleSided, int normalTex, int emissiveTex, float emissiveStrength)
		{
			JsonObject jsonObject = new JsonObject
			{
				["metallicFactor"] = 0.0,
				["roughnessFactor"] = 0.8
			};
			if (tex >= 0)
			{
				jsonObject["baseColorTexture"] = new JsonObject { ["index"] = tex };
			}
			if (tint != null)
			{
				jsonObject["baseColorFactor"] = new JsonArray(new JsonNode[4]
				{
					tint[0],
					tint[1],
					tint[2],
					1.0
				});
			}
			JsonObject jsonObject2 = new JsonObject
			{
				["name"] = name,
				["pbrMetallicRoughness"] = jsonObject,
				["alphaMode"] = alpha,
				["doubleSided"] = doubleSided
			};
			if (normalTex >= 0)
			{
				jsonObject2["normalTexture"] = new JsonObject
				{
					["index"] = normalTex,
					["scale"] = 1.0
				};
			}
			if (emissiveTex >= 0)
			{
				jsonObject2["emissiveTexture"] = new JsonObject { ["index"] = emissiveTex };
				jsonObject2["emissiveFactor"] = new JsonArray(new JsonNode[3] { 1.0, 1.0, 1.0 });
				if (emissiveStrength > 1f)
				{
					jsonObject2["extensions"] = new JsonObject { ["KHR_materials_emissive_strength"] = new JsonObject { ["emissiveStrength"] = emissiveStrength } };
					_emissiveStrength = true;
				}
			}
			if (alpha == "MASK")
			{
				jsonObject2["alphaCutoff"] = 0.4;
			}
			_materials.Add(jsonObject2);
			return _materials.Count - 1;
		}

		public JsonObject AddPrimitive(float[] pos, float[]? nor, float[]? uv, uint[] idx, int mat, float[]? tan, byte[]? joints = null, float[]? weights = null, float[]? uv2 = null)
		{
			int num = pos.Length / 3;
			float[] array = new float[3]
			{
				float.MaxValue,
				float.MaxValue,
				float.MaxValue
			};
			float[] array2 = new float[3]
			{
				float.MinValue,
				float.MinValue,
				float.MinValue
			};
			for (int i = 0; i < num; i++)
			{
				for (int j = 0; j < 3; j++)
				{
					array[j] = Math.Min(array[j], pos[i * 3 + j]);
					array2[j] = Math.Max(array2[j], pos[i * 3 + j]);
				}
			}
			JsonObject jsonObject = new JsonObject();
			_accessors.Add(new JsonObject
			{
				["bufferView"] = View(F(pos), 34962),
				["componentType"] = 5126,
				["count"] = num,
				["type"] = "VEC3",
				["min"] = new JsonArray(new JsonNode[3]
				{
					array[0],
					array[1],
					array[2]
				}),
				["max"] = new JsonArray(new JsonNode[3]
				{
					array2[0],
					array2[1],
					array2[2]
				})
			});
			jsonObject["POSITION"] = _accessors.Count - 1;
			if (nor != null)
			{
				_accessors.Add(new JsonObject
				{
					["bufferView"] = View(F(nor), 34962),
					["componentType"] = 5126,
					["count"] = num,
					["type"] = "VEC3"
				});
				jsonObject["NORMAL"] = _accessors.Count - 1;
			}
			if (uv != null)
			{
				_accessors.Add(new JsonObject
				{
					["bufferView"] = View(F(uv), 34962),
					["componentType"] = 5126,
					["count"] = num,
					["type"] = "VEC2"
				});
				jsonObject["TEXCOORD_0"] = _accessors.Count - 1;
			}
			if (uv2 != null)
			{
				_accessors.Add(new JsonObject
				{
					["bufferView"] = View(F(uv2), 34962),
					["componentType"] = 5126,
					["count"] = num,
					["type"] = "VEC2"
				});
				jsonObject["TEXCOORD_1"] = _accessors.Count - 1;
			}
			if (tan != null)
			{
				_accessors.Add(new JsonObject
				{
					["bufferView"] = View(F(tan), 34962),
					["componentType"] = 5126,
					["count"] = num,
					["type"] = "VEC4"
				});
				jsonObject["TANGENT"] = _accessors.Count - 1;
			}
			if (joints != null && weights != null)
			{
				_accessors.Add(new JsonObject
				{
					["bufferView"] = View(joints, 34962),
					["componentType"] = 5121,
					["count"] = num,
					["type"] = "VEC4"
				});
				jsonObject["JOINTS_0"] = _accessors.Count - 1;
				_accessors.Add(new JsonObject
				{
					["bufferView"] = View(F(weights), 34962),
					["componentType"] = 5126,
					["count"] = num,
					["type"] = "VEC4"
				});
				jsonObject["WEIGHTS_0"] = _accessors.Count - 1;
			}
			byte[] array3 = new byte[idx.Length * 4];
			Buffer.BlockCopy(idx, 0, array3, 0, array3.Length);
			_accessors.Add(new JsonObject
			{
				["bufferView"] = View(array3, 34963),
				["componentType"] = 5125,
				["count"] = idx.Length,
				["type"] = "SCALAR"
			});
			JsonObject jsonObject2 = new JsonObject
			{
				["attributes"] = jsonObject,
				["indices"] = _accessors.Count - 1,
				["mode"] = 4
			};
			if (mat >= 0)
			{
				jsonObject2["material"] = mat;
			}
			return jsonObject2;
		}

		public void AddMesh(string name, List<JsonObject> prims, int skin = -1)
		{
			JsonArray jsonArray = new JsonArray();
			foreach (JsonObject prim in prims)
			{
				jsonArray.Add(prim);
			}
			_meshes.Add(new JsonObject
			{
				["name"] = name,
				["primitives"] = jsonArray
			});
			JsonObject jsonObject = new JsonObject
			{
				["name"] = name,
				["mesh"] = _meshes.Count - 1
			};
			if (skin >= 0)
			{
				jsonObject["skin"] = skin;
			}
			_nodes.Add(jsonObject);
			_scene.Add(_nodes.Count - 1);
		}

		private static JsonArray Arr(params double[] v)
		{
			JsonArray jsonArray = new JsonArray();
			foreach (double value in v)
			{
				jsonArray.Add(value);
			}
			return jsonArray;
		}

		public int AddSkeleton(PedSkeleton sk)
		{
			int count = _nodes.Count;
			int num = count + 1;
			double[] skeletonRootRotation = SkeletonRootRotation;
			JsonArray jsonArray = new JsonArray();
			_nodes.Add(new JsonObject
			{
				["name"] = "gta_root",
				["rotation"] = Arr(skeletonRootRotation[0], skeletonRootRotation[1], skeletonRootRotation[2], skeletonRootRotation[3]),
				["children"] = jsonArray
			});
			_scene.Add(count);
			JsonObject[] array = new JsonObject[sk.Bones.Count];
			for (int i = 0; i < array.Length; i++)
			{
				PedBone pedBone = sk.Bones[i];
				Vector3 localTranslation = pedBone.LocalTranslation;
				Quaternion localRotation = pedBone.LocalRotation;
				Vector3 localScale = pedBone.LocalScale;
				double num2 = Math.Sqrt(localRotation.X * localRotation.X + localRotation.Y * localRotation.Y + localRotation.Z * localRotation.Z + localRotation.W * localRotation.W);
				if (num2 < 1E-09)
				{
					num2 = 1.0;
				}
				JsonObject jsonObject = new JsonObject();
				jsonObject["name"] = pedBone.Name;
				jsonObject["translation"] = Arr(localTranslation.X, localTranslation.Y, localTranslation.Z);
				jsonObject["rotation"] = Arr((double)localRotation.X / num2, (double)localRotation.Y / num2, (double)localRotation.Z / num2, (double)localRotation.W / num2);
				JsonObject jsonObject2 = jsonObject;
				if ((double)Math.Abs(localScale.X - 1f) > 1E-06 || (double)Math.Abs(localScale.Y - 1f) > 1E-06 || (double)Math.Abs(localScale.Z - 1f) > 1E-06)
				{
					jsonObject2["scale"] = Arr(localScale.X, localScale.Y, localScale.Z);
				}
				array[i] = jsonObject2;
				_nodes.Add(jsonObject2);
			}
			for (int j = 0; j < array.Length; j++)
			{
				int parent = sk.Bones[j].Parent;
				if (parent < 0)
				{
					jsonArray.Add(num + j);
					continue;
				}
				JsonArray jsonArray2 = array[parent]["children"] as JsonArray;
				if (jsonArray2 == null)
				{
					jsonArray2 = (JsonArray)(array[parent]["children"] = new JsonArray());
				}
				jsonArray2.Add(num + j);
			}
			return num;
		}

		public int AddSkin(PedSkeleton sk, int first)
		{
			Matrix[] array = sk.BindWorld();
			Matrix skeletonRootMatrix = SkeletonRootMatrix;
			float[] array2 = new float[array.Length * 16];
			JsonArray jsonArray = new JsonArray();
			for (int i = 0; i < array.Length; i++)
			{
				Matrix matrix = Matrix.Invert(array[i] * skeletonRootMatrix);
				matrix.M14 = 0f;
				matrix.M24 = 0f;
				matrix.M34 = 0f;
				matrix.M44 = 1f;
				matrix.ToArray().CopyTo(array2, i * 16);
				jsonArray.Add(first + i);
			}
			_accessors.Add(new JsonObject
			{
				["bufferView"] = View(F(array2), null),
				["componentType"] = 5126,
				["count"] = array.Length,
				["type"] = "MAT4"
			});
			_skins.Add(new JsonObject
			{
				["name"] = PedSkeleton.PedName(sk.Gender),
				["inverseBindMatrices"] = _accessors.Count - 1,
				["skeleton"] = first - 1,
				["joints"] = jsonArray
			});
			return _skins.Count - 1;
		}

		public void AddAnimation(PedAnimClip clip, int first, int boneCount)
		{
			float[] times = clip.Times;
			_accessors.Add(new JsonObject
			{
				["bufferView"] = View(F(times), null),
				["componentType"] = 5126,
				["count"] = times.Length,
				["type"] = "SCALAR",
				["min"] = Arr(times[0]),
				["max"] = Arr(times[^1])
			});
			int input = _accessors.Count - 1;
			JsonArray samplers = new JsonArray();
			JsonArray channels = new JsonArray();
			int key;
			float[] value;
			foreach (KeyValuePair<int, float[]> rotation in clip.Rotations)
			{
				rotation.Deconstruct(out key, out value);
				int bone = key;
				float[] values = value;
				Channel(bone, values, 4, "rotation");
			}
			foreach (KeyValuePair<int, float[]> translation in clip.Translations)
			{
				translation.Deconstruct(out key, out value);
				int bone2 = key;
				float[] values2 = value;
				Channel(bone2, values2, 3, "translation");
			}
			_animations.Add(new JsonObject
			{
				["name"] = clip.Name,
				["samplers"] = samplers,
				["channels"] = channels
			});
			void Channel(int num, float[] array, int width, string path)
			{
				if (num < 0 || num >= boneCount)
				{
					throw new ArgumentOutOfRangeException("clip", $"кость {num} вне скелета");
				}
				if (array.Length != times.Length * width)
				{
					throw new ArgumentException($"кость {num}, {path}: {array.Length} чисел на {times.Length} ключей");
				}
				_accessors.Add(new JsonObject
				{
					["bufferView"] = View(F(array), null),
					["componentType"] = 5126,
					["count"] = times.Length,
					["type"] = ((width == 4) ? "VEC4" : "VEC3")
				});
				samplers.Add(new JsonObject
				{
					["input"] = input,
					["output"] = _accessors.Count - 1,
					["interpolation"] = "LINEAR"
				});
				channels.Add(new JsonObject
				{
					["sampler"] = samplers.Count - 1,
					["target"] = new JsonObject
					{
						["node"] = first + num,
						["path"] = path
					}
				});
			}
		}

		public byte[] Build()
		{
			while (_bin.Length % 4 != 0L)
			{
				_bin.WriteByte(0);
			}
			JsonArray jsonArray = new JsonArray();
			foreach (int item in _scene)
			{
				jsonArray.Add(item);
			}
			JsonObject jsonObject = new JsonObject();
			jsonObject["asset"] = new JsonObject
			{
				["version"] = "2.0",
				["generator"] = "Miami Graphics PedPreviewGlbWriter"
			};
			jsonObject["scene"] = 0;
			jsonObject["scenes"] = new JsonArray(new JsonNode[1]
			{
				new JsonObject { ["nodes"] = jsonArray }
			});
			jsonObject["nodes"] = _nodes;
			JsonObject jsonObject2 = jsonObject;
			if (_meshes.Count > 0)
			{
				jsonObject2["meshes"] = _meshes;
			}
			if (_materials.Count > 0)
			{
				jsonObject2["materials"] = _materials;
			}
			if (_skins.Count > 0)
			{
				jsonObject2["skins"] = _skins;
			}
			if (_animations.Count > 0)
			{
				jsonObject2["animations"] = _animations;
			}
			jsonObject2["accessors"] = _accessors;
			jsonObject2["bufferViews"] = _views;
			jsonObject2["buffers"] = new JsonArray(new JsonNode[1]
			{
				new JsonObject { ["byteLength"] = _bin.Length }
			});
			if (_emissiveStrength)
			{
				jsonObject2["extensionsUsed"] = new JsonArray(new JsonNode[1] { "KHR_materials_emissive_strength" });
			}
			if (_images.Count > 0)
			{
				jsonObject2["images"] = _images;
				jsonObject2["textures"] = _textures;
				jsonObject2["samplers"] = new JsonArray(new JsonNode[1]
				{
					new JsonObject
					{
						["magFilter"] = 9729,
						["minFilter"] = 9987,
						["wrapS"] = 10497,
						["wrapT"] = 10497
					}
				});
			}
			byte[] bytes = Encoding.UTF8.GetBytes(jsonObject2.ToJsonString());
			int num = (bytes.Length + 3) & -4;
			byte[] array = new byte[num];
			Array.Fill(array, (byte)32);
			bytes.CopyTo(array, 0);
			byte[] array2 = _bin.ToArray();
			MemoryStream o = new MemoryStream();
			try
			{
				U(1179937895u);
				U(2u);
				U((uint)(20 + num + 8 + array2.Length));
				U((uint)num);
				U(1313821514u);
				o.Write(array);
				U((uint)array2.Length);
				U(5130562u);
				o.Write(array2);
				return o.ToArray();
			}
			finally
			{
				if (o != null)
				{
					((IDisposable)o).Dispose();
				}
			}
			void U(uint x)
			{
				o.Write(BitConverter.GetBytes(x));
			}
		}

		public int AddChild(int parent, JsonObject node)
		{
			_nodes.Add(node);
			int num = _nodes.Count - 1;
			JsonObject jsonObject = (JsonObject)_nodes[parent];
			JsonArray jsonArray = jsonObject["children"] as JsonArray;
			if (jsonArray == null)
			{
				jsonArray = (JsonArray)(jsonObject["children"] = new JsonArray());
			}
			jsonArray.Add(num);
			return num;
		}

		public int AddJointSkin(string name, IReadOnlyList<int> joints, IReadOnlyList<Matrix> ibm, int skeleton)
		{
			float[] array = new float[joints.Count * 16];
			JsonArray jsonArray = new JsonArray();
			for (int i = 0; i < joints.Count; i++)
			{
				Matrix matrix = ibm[i];
				matrix.M14 = 0f;
				matrix.M24 = 0f;
				matrix.M34 = 0f;
				matrix.M44 = 1f;
				matrix.ToArray().CopyTo(array, i * 16);
				jsonArray.Add(joints[i]);
			}
			_accessors.Add(new JsonObject
			{
				["bufferView"] = View(F(array), null),
				["componentType"] = 5126,
				["count"] = joints.Count,
				["type"] = "MAT4"
			});
			_skins.Add(new JsonObject
			{
				["name"] = name,
				["inverseBindMatrices"] = _accessors.Count - 1,
				["skeleton"] = skeleton,
				["joints"] = jsonArray
			});
			return _skins.Count - 1;
		}

		public void AddAnimation(PedAnimClip clip, int first, int boneCount, IReadOnlyList<(int[] Nodes, PedAnimClip Clip)> extra)
		{
			float[] times = clip.Times;
			_accessors.Add(new JsonObject
			{
				["bufferView"] = View(F(times), null),
				["componentType"] = 5126,
				["count"] = times.Length,
				["type"] = "SCALAR",
				["min"] = Arr(times[0]),
				["max"] = Arr(times[^1])
			});
			int input = _accessors.Count - 1;
			JsonArray samplers = new JsonArray();
			JsonArray channels = new JsonArray();
			int key;
			float[] value;
			foreach (KeyValuePair<int, float[]> rotation in clip.Rotations)
			{
				rotation.Deconstruct(out key, out value);
				int bone = key;
				float[] values = value;
				Channel(PedNode(bone), values, 4, "rotation");
			}
			foreach (KeyValuePair<int, float[]> translation in clip.Translations)
			{
				translation.Deconstruct(out key, out value);
				int bone2 = key;
				float[] values2 = value;
				Channel(PedNode(bone2), values2, 3, "translation");
			}
			foreach (var (array, pedAnimClip) in extra)
			{
				if (pedAnimClip.Times.Length != times.Length)
				{
					continue;
				}
				foreach (KeyValuePair<int, float[]> rotation2 in pedAnimClip.Rotations)
				{
					rotation2.Deconstruct(out key, out value);
					int num = key;
					float[] values3 = value;
					if (num < array.Length)
					{
						Channel(array[num], values3, 4, "rotation");
					}
				}
				foreach (KeyValuePair<int, float[]> translation2 in pedAnimClip.Translations)
				{
					translation2.Deconstruct(out key, out value);
					int num2 = key;
					float[] values4 = value;
					if (num2 < array.Length)
					{
						Channel(array[num2], values4, 3, "translation");
					}
				}
			}
			_animations.Add(new JsonObject
			{
				["name"] = clip.Name,
				["samplers"] = samplers,
				["channels"] = channels
			});
			void Channel(int node, float[] array2, int width, string path)
			{
				if (array2.Length != times.Length * width)
				{
					throw new ArgumentException($"узел {node}, {path}: {array2.Length} чисел на {times.Length} ключей");
				}
				_accessors.Add(new JsonObject
				{
					["bufferView"] = View(F(array2), null),
					["componentType"] = 5126,
					["count"] = times.Length,
					["type"] = ((width == 4) ? "VEC4" : "VEC3")
				});
				samplers.Add(new JsonObject
				{
					["input"] = input,
					["output"] = _accessors.Count - 1,
					["interpolation"] = "LINEAR"
				});
				channels.Add(new JsonObject
				{
					["sampler"] = samplers.Count - 1,
					["target"] = new JsonObject
					{
						["node"] = node,
						["path"] = path
					}
				});
			}
			int PedNode(int num3)
			{
				if (num3 < 0 || num3 >= boneCount)
				{
					throw new ArgumentOutOfRangeException("clip", $"кость {num3} вне скелета");
				}
				return first + num3;
			}
		}
	}

	private sealed class PropMaterials
	{
		private readonly GlbBuilder _w;

		private readonly string _name;

		private readonly List<string> _notes;

		private readonly ShaderFX[] _shaders;

		private readonly Dictionary<string, Texture> _tex = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);

		private readonly Dictionary<int, int> _mat = new Dictionary<int, int>();

		private readonly Dictionary<string, int> _img = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

		public PropMaterials(GlbBuilder w, PedAnimProp p, List<string> notes)
		{
			_w = w;
			_name = p.Name;
			_notes = notes;
			_shaders = p.Drawable.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
			Texture[] array = p.Drawable.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
			foreach (Texture texture in array)
			{
				if (texture != null && !string.IsNullOrEmpty(texture.Name))
				{
					_tex.TryAdd(texture.Name, texture);
				}
			}
			foreach (Texture texture2 in p.Textures)
			{
				if (!string.IsNullOrEmpty(texture2.Name))
				{
					_tex.TryAdd(texture2.Name, texture2);
				}
			}
		}

		public int For(int si)
		{
			if (_mat.TryGetValue(si, out var value))
			{
				return value;
			}
			ShaderFX shaderFX = ((si < _shaders.Length) ? _shaders[si] : null);
			Refs refs = ShaderRefs(shaderFX);
			string text = ((shaderFX != null) ? HashName(shaderFX.Name) : "?");
			string text2 = text.ToLowerInvariant();
			int value2 = -1;
			if (refs.Diffuse != null && _tex.TryGetValue(refs.Diffuse, out Texture value3))
			{
				string key = "D|" + refs.Diffuse + "|" + text2.Contains("alpha");
				if (!_img.TryGetValue(key, out value2))
				{
					PedDiffuse pedDiffuse = Prepare(shaderFX, text, value3, null, null, _notes);
					value2 = ((pedDiffuse == null) ? (-1) : _w.AddImage(EncodePng(Shrink(pedDiffuse.Rgba, pedDiffuse.Width, pedDiffuse.Height, out var ow, out var oh), ow, oh)));
					_img[key] = value2;
				}
			}
			if (value2 < 0)
			{
				_notes.Add($"{_name}: {text}#{si} без цвета ({refs.Diffuse ?? "нет DiffuseSampler"})");
			}
			string text3;
			if (text2.Contains("glass") || text2.Contains("alpha") || text2.Contains("decal"))
			{
				text3 = "BLEND";
			}
			else
			{
				text3 = (text2.Contains("cutout") ? "MASK" : "OPAQUE");
			}
			int value4 = -1;
			if (refs.Normal != null && _tex.TryGetValue(refs.Normal, out Texture value5) && !_img.TryGetValue("N|" + refs.Normal, out value4))
			{
				value4 = -1;
				byte[] array = DecodeRgba(value5);
				if (array != null)
				{
					bool flag = IsDirectXNormal(array, value5.Width, value5.Height, out var _);
					for (int i = 0; i < array.Length; i += 4)
					{
						if (flag)
						{
							array[i + 1] = (byte)(255 - array[i + 1]);
						}
						array[i + 3] = byte.MaxValue;
					}
					value4 = _w.AddImage(EncodePng(Shrink(array, value5.Width, value5.Height, out var ow2, out var oh2), ow2, oh2));
				}
				_img["N|" + refs.Normal] = value4;
			}
			bool flag2 = text2.Contains("emissive") && value2 >= 0;
			float emissiveStrength = (flag2 ? Math.Clamp((refs.Emissive > 0f) ? refs.Emissive : 1f, 1f, 4f) : 0f);
			value = _w.AddMaterial($"{text}#{si}:{refs.Diffuse}", value2, null, text3, text3 != "OPAQUE", value4, flag2 ? value2 : (-1), emissiveStrength);
			_mat[si] = value;
			return value;
		}
	}

	private const uint DiffuseSamplerHash = 4059966321u;

	private const uint PaletteSamplerHash = 2878898974u;

	private const uint BumpSamplerHash = 1186448975u;

	private const uint SpecSamplerHash = 1619499462u;

	private const uint EmissiveMultiplierHash = 1592520008u;

	public const string SkeletonRootName = "gta_root";

	public static readonly double[] SkeletonRootRotation;

	private static readonly uint[] Crc;

	private const int PropTextureMax = 1024;

	private static readonly bool PropShaderNames;

	public static Matrix SkeletonRootMatrix => Matrix.RotationQuaternion(new Quaternion((float)SkeletonRootRotation[0], (float)SkeletonRootRotation[1], (float)SkeletonRootRotation[2], (float)SkeletonRootRotation[3]));

	static PedPreviewGlbWriter()
	{
		SkeletonRootRotation = new double[4] { -0.7071067811865476, 0.0, 0.0, 0.7071067811865476 };
		Crc = Enumerable.Range(0, 256).Select((int n) =>
		{
			uint num2 = (uint)n;
			for (int i = 0; i < 8; i++)
			{
				num2 = (((num2 & 1) != 0) ? (0xEDB88320u ^ (num2 >> 1)) : (num2 >> 1));
			}
			return num2;
		}).ToArray();
		PropShaderNames = EnsurePropShaderNames();
		string[] array = new string[39]
		{
			"default", "normal", "normal_spec", "ped", "ped_alpha", "ped_cloth", "ped_cloth_enveff", "ped_decal", "ped_decal_decoration", "ped_decal_exp",
			"ped_decal_nodiff", "ped_default", "ped_default_cloth", "ped_default_enveff", "ped_default_mp", "ped_default_palette", "ped_emissive", "ped_enveff", "ped_fur", "ped_hair_cutout_alpha",
			"ped_hair_spiked", "ped_nopeddamagedecals", "ped_palette", "ped_wrinkle", "ped_wrinkle_cloth", "ped_wrinkle_cloth_enveff", "ped_wrinkle_cs", "ped_wrinkle_enveff", "ped_decal_medals", "ped_decal_expensive",
			"ped_alpha_cutout", "ped_hair_long", "cutout", "alpha", "decal", "spec", "emissive", "cloth_default", "cloth_normal_spec"
		};
		foreach (string obj in array)
		{
			JenkIndex.Ensure(obj);
			JenkIndex.Ensure(obj + ".sps");
		}
	}

	public static Drawable PickDrawable(YddFile ydd)
	{
		return (ydd.Drawables ?? Array.Empty<Drawable>()).FirstOrDefault((Drawable d) => d != null && d.DrawableModels?.High?.Length > 0) ?? throw new InvalidDataException("В YDD нет drawable с High LOD");
	}

	public static IReadOnlyList<Texture> TexturesOf(YtdFile ytd)
	{
		IReadOnlyList<Texture> readOnlyList = ytd.TextureDict?.Textures?.data_items?.Where((Texture t) => t != null).ToList();
		return readOnlyList ?? Array.Empty<Texture>();
	}

	public static PedGlbResult Write(Drawable d, PedGlbOptions o)
	{
		PedGlbOptions o2 = o;
		List<string> notes = new List<string>();
		int missing = 0;
		Dictionary<string, Texture> tex = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);
		List<string> order = new List<string>();
		foreach (Texture texture2 in o2.Textures)
		{
			if (!string.IsNullOrEmpty(texture2.Name) && tex.TryAdd(texture2.Name, texture2))
			{
				order.Add(texture2.Name);
			}
		}
		Texture[] array = d.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
		foreach (Texture texture in array)
		{
			if (texture != null && !string.IsNullOrEmpty(texture.Name) && tex.TryAdd(texture.Name, texture))
			{
				order.Add(texture.Name);
			}
		}
		ShaderFX[] shaders = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		HashSet<string> ytdNames = new HashSet<string>(from t in o2.Textures
			where !string.IsNullOrEmpty(t.Name)
			select t.Name, StringComparer.OrdinalIgnoreCase);
		string variationDiffuse = o2.Textures.Select((Texture t) => t.Name).FirstOrDefault((string n) => !string.IsNullOrEmpty(n) && !n.EndsWith("_n", StringComparison.OrdinalIgnoreCase) && !n.EndsWith("_s", StringComparison.OrdinalIgnoreCase) && !n.EndsWith("pal", StringComparison.OrdinalIgnoreCase));
		GlbBuilder w = new GlbBuilder();
		Dictionary<string, int> imgIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		Dictionary<int, int> matIndex = new Dictionary<int, int>();
		List<string> matNames = new List<string>();
		List<JsonObject> list = new List<JsonObject>();
		float[] array2 = new float[3]
		{
			float.MaxValue,
			float.MaxValue,
			float.MaxValue
		};
		float[] array3 = new float[3]
		{
			float.MinValue,
			float.MinValue,
			float.MinValue
		};
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		PedSkeleton pedSkeleton = (o2.Skin ? o2.Skeleton : null);
		int num4;
		if (pedSkeleton != null)
		{
			int? rigidBone = o2.RigidBone;
			if (rigidBone.HasValue)
			{
				int valueOrDefault = rigidBone.GetValueOrDefault();
				if (valueOrDefault >= 0 && valueOrDefault < pedSkeleton.Bones.Count)
				{
					num4 = valueOrDefault;
					goto IL_02dc;
				}
			}
		}
		num4 = -1;
		goto IL_02dc;
		IL_02dc:
		int num5 = num4;
		Matrix transform = ((num5 >= 0) ? pedSkeleton.BindWorld()[num5] : Matrix.Identity);
		DrawableModel[] array4 = d.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		for (int i = 0; i < array4.Length; i++)
		{
			DrawableGeometry[] array5 = array4[i].Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array5)
			{
				VertexData vertexData = drawableGeometry.VertexData;
				VertexDeclaration vertexDeclaration = vertexData?.Info;
				if (vertexData == null || vertexDeclaration == null || drawableGeometry.IndexBuffer?.Indices == null)
				{
					continue;
				}
				if (o2.DropFur && drawableGeometry.ShaderID < shaders.Length)
				{
					ShaderFX shaderFX = shaders[drawableGeometry.ShaderID];
					if (shaderFX != null && HashName(shaderFX.Name).StartsWith("ped_fur", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
				}
				int vertexCount = vertexData.VertexCount;
				float[] array6 = new float[vertexCount * 3];
				float[] array7 = new float[vertexCount * 3];
				float[] array8 = new float[vertexCount * 2];
				float[] array9 = new float[vertexCount * 4];
				byte[] array10 = ((pedSkeleton != null) ? new byte[vertexCount * 4] : null);
				float[] array11 = ((pedSkeleton != null) ? new float[vertexCount * 4] : null);
				bool flag = ((vertexDeclaration.Flags >> 3) & 1) == 1;
				bool flag2 = ((vertexDeclaration.Flags >> 6) & 1) == 1;
				float[] array12 = ((o2.Uv2 && ((vertexDeclaration.Flags >> 7) & 1) == 1) ? new float[vertexCount * 2] : null);
				bool flag3 = o2.Normals != PedNormalMode.None && ((vertexDeclaration.Flags >> 14) & 1) == 1 && vertexDeclaration.GetComponentType(14) == VertexComponentType.Float4;
				for (int num7 = 0; num7 < vertexCount; num7++)
				{
					Vector3 vector = vertexData.GetVector3(num7, 0);
					if (num5 >= 0)
					{
						vector = Vector3.TransformCoordinate(vector, transform);
					}
					if (o2.Warp != null)
					{
						vector = o2.Warp(vector);
					}
					array6[num7 * 3] = vector.X;
					array6[num7 * 3 + 1] = vector.Z;
					array6[num7 * 3 + 2] = 0f - vector.Y;
					if (flag)
					{
						Vector3 normal = ReadNormal(vertexData, num7);
						if (num5 >= 0)
						{
							normal = Vector3.Normalize(Vector3.TransformNormal(normal, transform));
						}
						array7[num7 * 3] = normal.X;
						array7[num7 * 3 + 1] = normal.Z;
						array7[num7 * 3 + 2] = 0f - normal.Y;
					}
					if (flag2)
					{
						Vector2 vector2 = ReadUv(vertexData, num7);
						array8[num7 * 2] = vector2.X;
						array8[num7 * 2 + 1] = vector2.Y;
					}
					if (array12 != null)
					{
						Vector2 vector3 = ReadUv(vertexData, num7, 7);
						array12[num7 * 2] = vector3.X;
						array12[num7 * 2 + 1] = vector3.Y;
					}
					if (flag3)
					{
						Vector4 vector4 = vertexData.GetVector4(num7, 14);
						Vector3 normal2 = new Vector3(vector4.X, vector4.Y, vector4.Z);
						if (num5 >= 0)
						{
							normal2 = Vector3.TransformNormal(normal2, transform);
						}
						float num8 = normal2.Length();
						if (num8 < 1E-06f)
						{
							num8 = 1f;
						}
						array9[num7 * 4] = normal2.X / num8;
						array9[num7 * 4 + 1] = normal2.Z / num8;
						array9[num7 * 4 + 2] = (0f - normal2.Y) / num8;
						array9[num7 * 4 + 3] = ((!(vector4.W < 0f)) ? 1 : (-1));
					}
					if (num5 >= 0)
					{
						array10[num7 * 4] = (byte)num5;
						array10[num7 * 4 + 1] = (array10[num7 * 4 + 2] = (array10[num7 * 4 + 3] = 0));
						array11[num7 * 4] = 1f;
						array11[num7 * 4 + 1] = (array11[num7 * 4 + 2] = (array11[num7 * 4 + 3] = 0f));
					}
					else if (pedSkeleton != null && !SkinVertex(vertexData, num7, drawableGeometry.BoneIds, pedSkeleton.Bones.Count, array10, array11))
					{
						num3++;
					}
				}
				ushort[] indices = drawableGeometry.IndexBuffer.Indices;
				List<uint> list2 = new List<uint>(indices.Length);
				for (int num9 = 0; num9 + 2 < indices.Length; num9 += 3)
				{
					if (Drop(vertexData, indices[num9], indices[num9 + 1], indices[num9 + 2], o2))
					{
						num2++;
						continue;
					}
					list2.Add(indices[num9]);
					list2.Add(indices[num9 + 1]);
					list2.Add(indices[num9 + 2]);
				}
				if (list2.Count == 0)
				{
					continue;
				}
				foreach (uint item in list2)
				{
					for (int num10 = 0; num10 < 3; num10++)
					{
						array2[num10] = Math.Min(array2[num10], array6[item * 3 + num10]);
						array3[num10] = Math.Max(array3[num10], array6[item * 3 + num10]);
					}
				}
				num += list2.Count / 3;
				int mat = MaterialFor(drawableGeometry.ShaderID);
				list.Add(w.AddPrimitive(array6, flag ? array7 : null, flag2 ? array8 : null, list2.ToArray(), mat, (flag3 & flag) ? array9 : null, array10, array11, array12));
			}
		}
		if (list.Count == 0)
		{
			throw new InvalidDataException("В High LOD нет ни одного треугольника");
		}
		int skin = ((pedSkeleton != null) ? w.AddSkin(pedSkeleton, w.AddSkeleton(pedSkeleton)) : (-1));
		w.AddMesh(o2.MeshName, list, skin);
		if (num3 > 0)
		{
			notes.Add($"скин: {num3} вершин без весов - целиком на SKEL_ROOT");
		}
		return new PedGlbResult
		{
			Skinned = (pedSkeleton != null),
			UnweightedVertices = num3,
			Glb = w.Build(),
			Primitives = list.Count,
			Triangles = num,
			DroppedTriangles = num2,
			Min = array2,
			Max = array3,
			Materials = matNames,
			Notes = notes,
			MissingDiffuse = missing
		};
		int MaterialFor(int si)
		{
			if (matIndex.TryGetValue(si, out var value))
			{
				return value;
			}
			ShaderFX shaderFX2 = ((si < shaders.Length) ? shaders[si] : null);
			Refs refs = ShaderRefs(shaderFX2);
			string text = ((shaderFX2 != null) ? HashName(shaderFX2.Name) : "?");
			string text2 = ((refs.Diffuse != null && tex.ContainsKey(refs.Diffuse)) ? refs.Diffuse : (order.FirstOrDefault((string n) => n.Contains("_diff_", StringComparison.OrdinalIgnoreCase) && !n.EndsWith("pal", StringComparison.OrdinalIgnoreCase)) ?? order.FirstOrDefault()));
			if (o2.VariationDiffuse && variationDiffuse != null && (refs.Diffuse == null || !ytdNames.Contains(refs.Diffuse)))
			{
				text2 = variationDiffuse;
			}
			string text3 = text.ToLowerInvariant();
			bool flag4 = text3.Contains("emissive") && refs.Palette == null;
			int value2 = -1;
			PedDiffuse pedDiffuse = null;
			if (text2 != null)
			{
				string key = text2 + "|" + refs.Palette + "|" + (text3.Contains("hair") || text3.Contains("alpha"));
				bool flag5 = imgIndex.TryGetValue(key, out value2);
				if (!flag5 | flag4)
				{
					pedDiffuse = Prepare(shaderFX2, text, tex[text2], (refs.Palette != null && tex.TryGetValue(refs.Palette, out Texture value3)) ? value3 : null, text2.StartsWith("head_diff", StringComparison.OrdinalIgnoreCase) ? o2.HeadOverlays : null, notes);
					if (pedDiffuse == null && !flag5)
					{
						value2 = -1;
						missing++;
					}
					else if (pedDiffuse != null && !flag5)
					{
						value2 = w.AddImage(EncodePng(pedDiffuse.Rgba, pedDiffuse.Width, pedDiffuse.Height));
						imgIndex[key] = value2;
					}
				}
			}
			else
			{
				notes.Add($"shader[{si}] {text}: нет диффуза");
				missing++;
			}
			string alpha = "OPAQUE";
			bool doubleSided = false;
			if (text3.Contains("hair"))
			{
				alpha = "MASK";
				doubleSided = true;
			}
			else if (text3.Contains("decal") && !text3.Contains("nopeddamagedecals"))
			{
				alpha = "BLEND";
			}
			else if (text3.Contains("alpha"))
			{
				alpha = "BLEND";
			}
			else if (text3.Contains("cutout"))
			{
				alpha = "MASK";
			}
			int value4 = -1;
			if (o2.Normals != PedNormalMode.None && refs.Normal != null && tex.TryGetValue(refs.Normal, out Texture value5))
			{
				(Texture, byte[]) tuple = ((o2.Uv2 && refs.Spec != null && tex.TryGetValue(refs.Spec, out Texture value6)) ? (value6, DecodeRgba(value6)) : default((Texture, byte[])));
				string key2 = "N|" + refs.Normal + ((tuple.Item2 != null) ? ("|M" + refs.Spec) : "");
				if (!imgIndex.TryGetValue(key2, out value4))
				{
					byte[] array13 = DecodeRgba(value5);
					if (array13 != null)
					{
						bool flag6 = IsDirectXNormal(array13, value5.Width, value5.Height, out var corr);
						bool flag7 = (o2.Normals == PedNormalMode.Auto) & flag6;
						int width = value5.Width;
						int height = value5.Height;
						for (int num11 = 0; num11 < array13.Length; num11 += 4)
						{
							if (flag7)
							{
								array13[num11 + 1] = (byte)(255 - array13[num11 + 1]);
							}
							array13[num11 + 3] = byte.MaxValue;
							if (tuple.Item2 != null)
							{
								int num12 = num11 / 4 % width;
								int num13 = (num11 / 4 / width * tuple.Item1.Height / height * tuple.Item1.Width + num12 * tuple.Item1.Width / width) * 4;
								if (tuple.Item2[num13 + 2] < 208)
								{
									array13[num11 + 3] = 128;
								}
							}
						}
						value4 = w.AddImage(EncodePng(array13, value5.Width, value5.Height));
						imgIndex[key2] = value4;
						notes.Add($"normal {refs.Normal}: ротор {corr:0.000} -> {(flag6 ? "DX" : "GL")}, зелёный {(flag7 ? "перевёрнут" : "как есть")}");
					}
				}
			}
			int emissiveTex = -1;
			float emissiveStrength = 0f;
			if ((pedDiffuse != null) & flag4)
			{
				emissiveStrength = ((refs.Emissive > 0f) ? refs.Emissive : 1f);
				byte[] array14 = new byte[pedDiffuse.Rgba.Length];
				long num14 = 0L;
				for (int num15 = 0; num15 < array14.Length; num15 += 4)
				{
					int num16 = pedDiffuse.Rgba[num15 + 3];
					if (num16 > 8)
					{
						num14++;
					}
					array14[num15] = (byte)(pedDiffuse.Rgba[num15] * num16 / 255);
					array14[num15 + 1] = (byte)(pedDiffuse.Rgba[num15 + 1] * num16 / 255);
					array14[num15 + 2] = (byte)(pedDiffuse.Rgba[num15 + 2] * num16 / 255);
					array14[num15 + 3] = byte.MaxValue;
				}
				if (num14 > 0)
				{
					emissiveTex = w.AddImage(EncodePng(array14, pedDiffuse.Width, pedDiffuse.Height));
				}
			}
			string text4 = $"{text}#{si}:{text2}";
			value = w.AddMaterial(text4, value2, o2.Tint, alpha, doubleSided, value4, emissiveTex, emissiveStrength);
			matNames.Add(text4);
			matIndex[si] = value;
			return value;
		}
	}

	public static byte[] WriteAnimation(PedSkeleton sk, PedAnimClip clip)
	{
		if (clip.Times.Length < 2)
		{
			throw new ArgumentException("В анимации меньше двух ключей", "clip");
		}
		GlbBuilder glbBuilder = new GlbBuilder();
		int first = glbBuilder.AddSkeleton(sk);
		glbBuilder.AddAnimation(clip, first, sk.Bones.Count);
		return glbBuilder.Build();
	}

	private static bool BlendReadable(VertexDeclaration d)
	{
		bool flag = PedVertexData.Has(d, VertexSemantics.BlendWeights) && PedVertexData.Has(d, VertexSemantics.BlendIndices);
		if (flag)
		{
			VertexComponentType vertexComponentType = PedVertexData.Type(d, VertexSemantics.BlendWeights);
			bool flag2 = vertexComponentType - 8 <= VertexComponentType.Half2;
			flag = flag2;
		}
		bool flag3 = flag;
		if (flag3)
		{
			VertexComponentType vertexComponentType = PedVertexData.Type(d, VertexSemantics.BlendIndices);
			bool flag2 = vertexComponentType - 8 <= VertexComponentType.Half2;
			flag3 = flag2;
		}
		return flag3;
	}

	internal static bool SkinVertex(VertexData vd, int v, ushort[]? boneIds, int boneCount, byte[] joints, float[] weights)
	{
		Span<int> span = stackalloc int[4];
		Span<float> span2 = stackalloc float[4];
		int num = 0;
		if (BlendReadable(vd.Info))
		{
			(byte[] Bones, byte[] Weights) tuple = PedVertexData.Blend(vd, v);
			byte[] item = tuple.Bones;
			byte[] item2 = tuple.Weights;
			for (int i = 0; i < 4; i++)
			{
				if (item2[i] == 0)
				{
					continue;
				}
				int num2 = item[i];
				if (boneIds != null && num2 < boneIds.Length)
				{
					num2 = boneIds[num2];
				}
				if (num2 < 0 || num2 >= boneCount || num2 > 255)
				{
					continue;
				}
				int num3 = -1;
				for (int j = 0; j < num; j++)
				{
					if (span[j] == num2)
					{
						num3 = j;
					}
				}
				if (num3 >= 0)
				{
					span2[num3] += (int)item2[i];
					continue;
				}
				span[num] = num2;
				span2[num] = (int)item2[i];
				num++;
			}
		}
		int num4 = v * 4;
		float num5 = 0f;
		for (int k = 0; k < num; k++)
		{
			num5 += span2[k];
		}
		if (num == 0 || num5 <= 0f)
		{
			joints[num4] = (joints[num4 + 1] = (joints[num4 + 2] = (joints[num4 + 3] = 0)));
			weights[num4] = 1f;
			weights[num4 + 1] = (weights[num4 + 2] = (weights[num4 + 3] = 0f));
			return false;
		}
		for (int l = 1; l < num; l++)
		{
			int num6 = l;
			while (num6 > 0 && span2[num6] > span2[num6 - 1])
			{
				ref float reference = ref span2[num6];
				ref float reference2 = ref span2[num6 - 1];
				float num7 = span2[num6 - 1];
				float num8 = span2[num6];
				reference = num7;
				reference2 = num8;
				ref int reference3 = ref span[num6];
				ref int reference4 = ref span[num6 - 1];
				int num9 = span[num6 - 1];
				int num10 = span[num6];
				reference3 = num9;
				reference4 = num10;
				num6--;
			}
		}
		for (int m = 0; m < 4; m++)
		{
			joints[num4 + m] = (byte)((m < num) ? ((byte)span[m]) : 0);
			weights[num4 + m] = ((m < num) ? (span2[m] / num5) : 0f);
		}
		return true;
	}

	public static PedDiffuse? Diffuse(Drawable d, Texture letter)
	{
		ShaderFX[] source = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		Texture[] source2 = d.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
		ShaderFX shaderFX = source.FirstOrDefault();
		Refs refs = ShaderRefs(shaderFX);
		Texture palette = ((refs.Palette != null) ? source2.FirstOrDefault((Texture t) => string.Equals(t?.Name, refs.Palette, StringComparison.OrdinalIgnoreCase)) : null);
		return Prepare(shaderFX, (shaderFX != null) ? HashName(shaderFX.Name) : "?", letter, palette, null, new List<string>());
	}

	private static PedDiffuse? Prepare(ShaderFX? s, string sname, Texture diffuse, Texture? palette, IReadOnlyList<PedOverlay>? overlays, List<string> notes)
	{
		byte[] array = DecodeRgba(diffuse);
		if (array == null)
		{
			notes.Add($"{diffuse.Name}: формат {diffuse.Format} не раскодирован");
			return null;
		}
		int width = diffuse.Width;
		int height = diffuse.Height;
		foreach (PedOverlay item in overlays ?? Array.Empty<PedOverlay>())
		{
			byte[] array2 = DecodeRgba(item.Texture);
			if (array2 == null)
			{
				notes.Add("overlay " + item.Texture.Name + ": не раскодирован");
				continue;
			}
			int width2 = item.Texture.Width;
			int height2 = item.Texture.Height;
			long num = 0L;
			byte[] tint = item.Tint;
			if (tint != null && tint.Length >= 3)
			{
				List<int> list = new List<int>();
				for (int i = 0; i < array2.Length; i += 4)
				{
					if (array2[i + 3] > 10)
					{
						list.Add(Math.Max(array2[i], Math.Max(array2[i + 1], array2[i + 2])));
					}
				}
				list.Sort();
				float num2 = Math.Max(1, (list.Count > 0) ? list[(int)((double)list.Count * 0.95)] : 255);
				for (int j = 0; j < array2.Length; j += 4)
				{
					float num3 = Math.Min(1f, (float)(int)Math.Max(array2[j], Math.Max(array2[j + 1], array2[j + 2])) / num2);
					for (int k = 0; k < 3; k++)
					{
						array2[j + k] = (byte)((float)(int)tint[k] * num3 + 0.5f);
					}
				}
			}
			for (int l = 0; l < height; l++)
			{
				for (int m = 0; m < width; m++)
				{
					int num4 = (l * height2 / height * width2 + m * width2 / width) * 4;
					int num5 = (l * width + m) * 4;
					float num6 = (float)(int)array2[num4 + 3] / 255f * item.Opacity;
					if (!(num6 <= 0f))
					{
						if (array2[num4 + 3] > 10)
						{
							num++;
						}
						for (int n = 0; n < 3; n++)
						{
							array[num5 + n] = (byte)((float)(int)array[num5 + n] * (1f - num6) + (float)(int)array2[num4 + n] * num6 + 0.5f);
						}
					}
				}
			}
			notes.Add($"overlay {item.Texture.Name} x{item.Opacity:0.##}{((item.Tint != null) ? $" цвет {item.Tint[0]},{item.Tint[1]},{item.Tint[2]}" : "")} -> {diffuse.Name}: {num} текселей");
		}
		if (palette != null)
		{
			byte[] array3 = DecodeRgba(palette);
			if (array3 != null)
			{
				int width3 = palette.Width;
				for (int num7 = 0; num7 < array.Length; num7 += 4)
				{
					int num8 = array[num7 + 3] * (width3 - 1) / 255 * 4;
					array[num7] = array3[num8];
					array[num7 + 1] = array3[num8 + 1];
					array[num7 + 2] = array3[num8 + 2];
					array[num7 + 3] = byte.MaxValue;
				}
				notes.Add("палитра " + palette.Name + " запечена в " + diffuse.Name);
			}
		}
		string text = sname.ToLowerInvariant();
		if (palette == null && (text.Contains("hair") || text.Contains("alpha")))
		{
			double num9 = 0.0;
			double num10 = 0.0;
			double num11 = 0.0;
			long num12 = 0L;
			for (int num13 = 0; num13 < array.Length; num13 += 4)
			{
				if (array[num13 + 3] > 200)
				{
					num9 += (double)(int)array[num13];
					num10 += (double)(int)array[num13 + 1];
					num11 += (double)(int)array[num13 + 2];
					num12++;
				}
			}
			if (num12 > 0)
			{
				byte b = (byte)(num9 / (double)num12);
				byte b2 = (byte)(num10 / (double)num12);
				byte b3 = (byte)(num11 / (double)num12);
				for (int num14 = 0; num14 < array.Length; num14 += 4)
				{
					if (array[num14 + 3] < 250)
					{
						float num15 = (float)(int)array[num14 + 3] / 255f;
						num15 *= num15;
						array[num14] = (byte)((float)(int)b + (float)(array[num14] - b) * num15);
						array[num14 + 1] = (byte)((float)(int)b2 + (float)(array[num14 + 1] - b2) * num15);
						array[num14 + 2] = (byte)((float)(int)b3 + (float)(array[num14 + 2] - b3) * num15);
					}
				}
				notes.Add($"бахрома {diffuse.Name} залита ({b},{b2},{b3})");
			}
		}
		return new PedDiffuse
		{
			Rgba = array,
			Width = width,
			Height = height
		};
	}

	public static byte[]? MeanColour(Texture t, int minAlpha = 200)
	{
		byte[] array = DecodeRgba(t);
		if (array == null)
		{
			return null;
		}
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		long num4 = 0L;
		for (int i = 0; i < array.Length; i += 4)
		{
			if (array[i + 3] > minAlpha)
			{
				num += (double)(int)array[i];
				num2 += (double)(int)array[i + 1];
				num3 += (double)(int)array[i + 2];
				num4++;
			}
		}
		if (num4 != 0L)
		{
			return new byte[3]
			{
				(byte)(num / (double)num4),
				(byte)(num2 / (double)num4),
				(byte)(num3 / (double)num4)
			};
		}
		return null;
	}

	private static Refs ShaderRefs(ShaderFX? s)
	{
		string diffuse = null;
		string palette = null;
		string normal = null;
		string spec = null;
		float emissive = 0f;
		ShaderParametersBlock shaderParametersBlock = s?.ParametersList;
		for (int i = 0; i < (shaderParametersBlock?.Parameters?.Length).GetValueOrDefault(); i++)
		{
			uint num = (uint)shaderParametersBlock.Hashes[i];
			object data = shaderParametersBlock.Parameters[i].Data;
			if (data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name))
			{
				switch (num)
				{
				case 4059966321u:
					diffuse = textureBase.Name;
					break;
				default:
					if (!textureBase.Name.Contains("_pal", StringComparison.OrdinalIgnoreCase))
					{
						switch (num)
						{
						case 1186448975u:
							normal = textureBase.Name;
							break;
						case 1619499462u:
							spec = textureBase.Name;
							break;
						}
						break;
					}
					goto case 2878898974u;
				case 2878898974u:
					palette = textureBase.Name;
					break;
				}
			}
			else if (num == 1592520008 && data is Vector4 vector)
			{
				emissive = vector.X;
			}
		}
		return new Refs(diffuse, palette, normal, emissive, spec);
	}

	private static bool Drop(VertexData vd, int a, int b, int c, PedGlbOptions o)
	{
		if (o.DropNear.Count == 0 && o.DropLongerThan <= 0f)
		{
			return false;
		}
		Vector3 vector = vd.GetVector3(a, 0);
		Vector3 vector2 = vd.GetVector3(b, 0);
		Vector3 vector3 = vd.GetVector3(c, 0);
		foreach (PedDropSphere item in o.DropNear)
		{
			Vector3[] array = new Vector3[3] { vector, vector2, vector3 };
			for (int i = 0; i < array.Length; i++)
			{
				Vector3 vector4 = array[i];
				float num = vector4.X - item.X;
				float num2 = vector4.Y - item.Y;
				float num3 = vector4.Z - item.Z;
				if (num * num + num2 * num2 + num3 * num3 <= item.Radius * item.Radius)
				{
					return true;
				}
			}
		}
		if (o.DropLongerThan > 0f && Math.Max((vector - vector2).Length(), Math.Max((vector2 - vector3).Length(), (vector3 - vector).Length())) > o.DropLongerThan)
		{
			return true;
		}
		return false;
	}

	internal static bool IsDirectXNormal(byte[] np, int nw, int nh, out double corr)
	{
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		for (int i = 1; i < nh - 1; i++)
		{
			for (int j = 1; j < nw - 1; j++)
			{
				double num4 = np[((i + 1) * nw + j) * 4] - np[((i - 1) * nw + j) * 4];
				double num5 = np[(i * nw + j + 1) * 4 + 1] - np[(i * nw + j - 1) * 4 + 1];
				num += num4 * num5;
				num2 += num4 * num4;
				num3 += num5 * num5;
			}
		}
		corr = num / Math.Sqrt(Math.Max(1E-09, num2 * num3));
		return corr > 0.0;
	}

	private static Vector3 ReadNormal(VertexData vd, int v)
	{
		VertexComponentType componentType = vd.Info.GetComponentType(3);
		Vector3 vector;
		if (componentType == VertexComponentType.Float3 || componentType == VertexComponentType.Float4)
		{
			vector = vd.GetVector3(v, 3);
		}
		else
		{
			int num = v * vd.VertexStride + vd.Info.GetComponentOffset(3);
			byte[] vertexBytes = vd.VertexBytes;
			vector = ((componentType != VertexComponentType.Half4) ? new Vector3((float)(sbyte)vertexBytes[num] / 127f, (float)(sbyte)vertexBytes[num + 1] / 127f, (float)(sbyte)vertexBytes[num + 2] / 127f) : new Vector3((float)BitConverter.ToHalf(vertexBytes, num), (float)BitConverter.ToHalf(vertexBytes, num + 2), (float)BitConverter.ToHalf(vertexBytes, num + 4)));
		}
		float num2 = vector.Length();
		if (!(num2 > 1E-06f))
		{
			return new Vector3(0f, 0f, 1f);
		}
		return vector / num2;
	}

	internal static Vector2 ReadUv(VertexData vd, int v, int component = 6)
	{
		VertexComponentType componentType = vd.Info.GetComponentType(component);
		int num = v * vd.VertexStride + vd.Info.GetComponentOffset(component);
		byte[] vertexBytes = vd.VertexBytes;
		if (componentType == VertexComponentType.Float2)
		{
			return new Vector2(BitConverter.ToSingle(vertexBytes, num), BitConverter.ToSingle(vertexBytes, num + 4));
		}
		return new Vector2((float)BitConverter.ToHalf(vertexBytes, num), (float)BitConverter.ToHalf(vertexBytes, num + 2));
	}

	internal static string HashName(uint h)
	{
		string text = JenkIndex.TryGetString(h);
		if (!string.IsNullOrEmpty(text))
		{
			return text;
		}
		return $"0x{h:X8}";
	}

	public static byte[]? DecodeRgba(Texture t)
	{
		byte[] array = null;
		try
		{
			array = DDSIO.GetPixels(t, 0);
		}
		catch
		{
		}
		if (array == null || array.Length < t.Width * t.Height * 4)
		{
			try
			{
				array = TextureCodec.PngToBgra(TextureCodec.ToPng(t)).Bgra;
			}
			catch
			{
				return null;
			}
			if (array.Length < t.Width * t.Height * 4)
			{
				return null;
			}
		}
		byte[] array2 = new byte[t.Width * t.Height * 4];
		for (int i = 0; i < array2.Length; i += 4)
		{
			array2[i] = array[i + 2];
			array2[i + 1] = array[i + 1];
			array2[i + 2] = array[i];
			array2[i + 3] = array[i + 3];
		}
		return array2;
	}

	public static byte[] EncodePng(byte[] rgba, int w, int h)
	{
		using (MemoryStream memoryStream = new MemoryStream())
		{
			memoryStream.Write(new byte[8] { 137, 80, 78, 71, 13, 10, 26, 10 });
			byte[] array = new byte[13];
			byte[] bytes = BitConverter.GetBytes(w);
			Array.Reverse(bytes);
			bytes.CopyTo(array, 0);
			byte[] bytes2 = BitConverter.GetBytes(h);
			Array.Reverse(bytes2);
			bytes2.CopyTo(array, 4);
			array[8] = 8;
			array[9] = 6;
			Chunk(memoryStream, "IHDR", array);
			using MemoryStream memoryStream2 = new MemoryStream();
			using (ZLibStream zLibStream = new ZLibStream(memoryStream2, CompressionLevel.Optimal, leaveOpen: true))
			{
				byte[] array2 = new byte[w * 4 + 1];
				for (int i = 0; i < h; i++)
				{
					array2[0] = 0;
					Buffer.BlockCopy(rgba, i * w * 4, array2, 1, w * 4);
					zLibStream.Write(array2);
				}
			}
			Chunk(memoryStream, "IDAT", memoryStream2.ToArray());
			Chunk(memoryStream, "IEND", Array.Empty<byte>());
			return memoryStream.ToArray();
		}
		static void Chunk(Stream s, string type, byte[] data)
		{
			byte[] bytes3 = BitConverter.GetBytes(data.Length);
			Array.Reverse(bytes3);
			s.Write(bytes3);
			byte[] array3 = new byte[4 + data.Length];
			Encoding.ASCII.GetBytes(type).CopyTo(array3, 0);
			data.CopyTo(array3, 4);
			s.Write(array3);
			uint num = uint.MaxValue;
			byte[] array4 = array3;
			foreach (byte b in array4)
			{
				num = Crc[(num ^ b) & 0xFF] ^ (num >> 8);
			}
			byte[] bytes4 = BitConverter.GetBytes(num ^ 0xFFFFFFFFu);
			Array.Reverse(bytes4);
			s.Write(bytes4);
		}
	}

	private static bool EnsurePropShaderNames()
	{
		string[] array = new string[44]
		{
			"glass", "glass_pv", "glass_pv_env", "glass_spec", "glass_normal_spec_reflect", "glass_emissive", "glass_emissive_alpha", "glass_emissivenight", "glass_breakable", "normal_alpha",
			"normal_spec_alpha", "normal_cutout", "normal_spec_cutout", "normal_decal", "normal_spec_decal", "normal_reflect", "normal_spec_reflect", "normal_spec_emissive", "normal_tnt", "normal_spec_tnt",
			"normal_um", "normal_spec_um", "default_um", "default_tnt", "cutout_um", "cutout_fence", "spec_alpha", "spec_decal", "decal_tnt", "emissive_alpha",
			"emissive_additive_alpha", "emissivestrong", "emissivestrong_alpha", "emissive_speclum", "emissivenight", "emissivenight_alpha", "weapon_normal_spec", "weapon_normal_spec_alpha", "weapon_normal_spec_cutout", "weapon_normal_spec_tnt",
			"weapon_normal_spec_palette", "weapon_normal_spec_detail_palette", "weapon_emissive_tnt", "weapon_emissivestrong_alpha"
		};
		foreach (string obj in array)
		{
			JenkIndex.Ensure(obj);
			JenkIndex.Ensure(obj + ".sps");
		}
		return true;
	}

	public static byte[] WriteAnimation(PedSkeleton sk, PedAnimClip clip, IReadOnlyList<PedAnimProp> props, List<string>? notes = null)
	{
		if (clip.Times.Length < 2)
		{
			throw new ArgumentException("В анимации меньше двух ключей", "clip");
		}
		_ = PropShaderNames;
		if (notes == null)
		{
			notes = new List<string>();
		}
		GlbBuilder glbBuilder = new GlbBuilder();
		int num = glbBuilder.AddSkeleton(sk);
		List<(int[], PedAnimClip)> list = new List<(int[], PedAnimClip)>();
		for (int i = 0; i < props.Count; i++)
		{
			PedAnimProp pedAnimProp = props[i];
			if (pedAnimProp.Bone < 0 || pedAnimProp.Bone >= sk.Bones.Count)
			{
				notes.Add($"{pedAnimProp.Name}: кость {pedAnimProp.Bone} вне скелета");
				continue;
			}
			try
			{
				Bone[] array = pedAnimProp.Drawable.Skeleton?.Bones?.Items ?? Array.Empty<Bone>();
				Matrix[] array2 = PropBind(array);
				List<JsonObject> list2 = PropPrimitives(glbBuilder, pedAnimProp, array2, notes);
				if (list2.Count == 0)
				{
					notes.Add(pedAnimProp.Name + ": в High LOD нет треугольников");
					continue;
				}
				Quaternion rotation = pedAnimProp.Rotation;
				rotation.Normalize();
				int num2 = glbBuilder.AddChild(num + pedAnimProp.Bone, new JsonObject
				{
					["name"] = $"mgprop{i}",
					["translation"] = Arr(pedAnimProp.Position.X, pedAnimProp.Position.Y, pedAnimProp.Position.Z),
					["rotation"] = Arr(rotation.X, rotation.Y, rotation.Z, rotation.W)
				});
				int[] array3 = new int[array.Length];
				for (int j = 0; j < array.Length; j++)
				{
					Bone bone = array[j];
					Quaternion rotation2 = bone.Rotation;
					rotation2.Normalize();
					JsonObject jsonObject = new JsonObject();
					jsonObject["name"] = $"mgprop{i}_{(string.IsNullOrEmpty(bone.Name) ? ("bone" + j) : bone.Name)}";
					jsonObject["translation"] = Arr(bone.Translation.X, bone.Translation.Y, bone.Translation.Z);
					jsonObject["rotation"] = Arr(rotation2.X, rotation2.Y, rotation2.Z, rotation2.W);
					JsonObject jsonObject2 = jsonObject;
					Vector3 vector = PropScale(bone.Scale);
					if ((double)Math.Abs(vector.X - 1f) > 1E-06 || (double)Math.Abs(vector.Y - 1f) > 1E-06 || (double)Math.Abs(vector.Z - 1f) > 1E-06)
					{
						jsonObject2["scale"] = Arr(vector.X, vector.Y, vector.Z);
					}
					int parent = ((bone.ParentIndex >= 0 && bone.ParentIndex < j) ? array3[bone.ParentIndex] : num2);
					array3[j] = glbBuilder.AddChild(parent, jsonObject2);
				}
				int skin = ((array.Length != 0) ? glbBuilder.AddJointSkin(pedAnimProp.Name, array3, array2.Select((Matrix m) => Matrix.Invert(m)).ToArray(), num2) : glbBuilder.AddJointSkin(pedAnimProp.Name, new int[1] { num2 }, new Matrix[1] { Matrix.Identity }, num2));
				glbBuilder.AddMesh($"mgprop{i}_{pedAnimProp.Name}", list2, skin);
				if (pedAnimProp.Anim != null && array.Length != 0)
				{
					list.Add((array3, pedAnimProp.Anim));
				}
			}
			catch (Exception ex)
			{
				notes.Add($"{pedAnimProp.Name}: {ex.GetType().Name}: {ex.Message}");
			}
		}
		glbBuilder.AddAnimation(clip, num, sk.Bones.Count, list);
		return glbBuilder.Build();
	}

	private static JsonArray Arr(params double[] v)
	{
		JsonArray jsonArray = new JsonArray();
		foreach (double value in v)
		{
			jsonArray.Add(value);
		}
		return jsonArray;
	}

	private static Vector3 PropScale(Vector3 s)
	{
		return new Vector3((s.X == 0f) ? 1f : s.X, (s.Y == 0f) ? 1f : s.Y, (s.Z == 0f) ? 1f : s.Z);
	}

	private static Matrix[] PropBind(Bone[] bones)
	{
		Matrix[] array = new Matrix[bones.Length];
		for (int i = 0; i < bones.Length; i++)
		{
			Bone bone = bones[i];
			Quaternion rotation = bone.Rotation;
			rotation.Normalize();
			Matrix matrix = Matrix.Scaling(PropScale(bone.Scale)) * Matrix.RotationQuaternion(rotation) * Matrix.Translation(bone.Translation);
			array[i] = ((bone.ParentIndex >= 0 && bone.ParentIndex < i) ? (matrix * array[bone.ParentIndex]) : matrix);
		}
		return array;
	}

	private static List<JsonObject> PropPrimitives(GlbBuilder w, PedAnimProp p, Matrix[] bind, List<string> notes)
	{
		PropMaterials propMaterials = new PropMaterials(w, p, notes);
		List<JsonObject> list = new List<JsonObject>();
		int num = 0;
		DrawableModel[] array = p.Drawable.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		foreach (DrawableModel drawableModel in array)
		{
			bool flag = bind.Length != 0 && drawableModel.HasSkin != 0;
			int num2 = ((bind.Length == 0 || flag) ? (-1) : ((drawableModel.BoneIndex < bind.Length) ? drawableModel.BoneIndex : 0));
			Matrix transform = ((num2 >= 0) ? bind[num2] : Matrix.Identity);
			bool flag2 = num2 >= 0 && !transform.IsIdentity;
			DrawableGeometry[] array2 = drawableModel.Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array2)
			{
				VertexData vertexData = drawableGeometry.VertexData;
				VertexDeclaration vertexDeclaration = vertexData?.Info;
				if (vertexData == null || vertexDeclaration == null || drawableGeometry.IndexBuffer?.Indices == null)
				{
					continue;
				}
				int vertexCount = vertexData.VertexCount;
				float[] array3 = new float[vertexCount * 3];
				float[] array4 = new float[vertexCount * 3];
				float[] array5 = new float[vertexCount * 2];
				float[] array6 = new float[vertexCount * 4];
				byte[] array7 = new byte[vertexCount * 4];
				float[] array8 = new float[vertexCount * 4];
				bool flag3 = ((vertexDeclaration.Flags >> 3) & 1) == 1;
				bool flag4 = ((vertexDeclaration.Flags >> 6) & 1) == 1;
				bool flag5 = ((vertexDeclaration.Flags >> 14) & 1) == 1 && vertexDeclaration.GetComponentType(14) == VertexComponentType.Float4;
				for (int k = 0; k < vertexCount; k++)
				{
					Vector3 coordinate = vertexData.GetVector3(k, 0);
					if (flag2)
					{
						coordinate = Vector3.TransformCoordinate(coordinate, transform);
					}
					array3[k * 3] = coordinate.X;
					array3[k * 3 + 1] = coordinate.Y;
					array3[k * 3 + 2] = coordinate.Z;
					if (flag3)
					{
						Vector3 normal = ReadNormal(vertexData, k);
						if (flag2)
						{
							normal = Vector3.Normalize(Vector3.TransformNormal(normal, transform));
						}
						array4[k * 3] = normal.X;
						array4[k * 3 + 1] = normal.Y;
						array4[k * 3 + 2] = normal.Z;
					}
					if (flag4)
					{
						Vector2 vector = ReadUv(vertexData, k);
						array5[k * 2] = vector.X;
						array5[k * 2 + 1] = vector.Y;
					}
					if (flag5)
					{
						Vector4 vector2 = vertexData.GetVector4(k, 14);
						Vector3 normal2 = new Vector3(vector2.X, vector2.Y, vector2.Z);
						if (flag2)
						{
							normal2 = Vector3.TransformNormal(normal2, transform);
						}
						float num3 = normal2.Length();
						if (num3 < 1E-06f)
						{
							num3 = 1f;
						}
						array6[k * 4] = normal2.X / num3;
						array6[k * 4 + 1] = normal2.Y / num3;
						array6[k * 4 + 2] = normal2.Z / num3;
						array6[k * 4 + 3] = ((!(vector2.W < 0f)) ? 1 : (-1));
					}
					if (flag)
					{
						if (!SkinVertex(vertexData, k, drawableGeometry.BoneIds, bind.Length, array7, array8))
						{
							num++;
						}
					}
					else
					{
						array7[k * 4] = (byte)Math.Max(num2, 0);
						array7[k * 4 + 1] = (array7[k * 4 + 2] = (array7[k * 4 + 3] = 0));
						array8[k * 4] = 1f;
						array8[k * 4 + 1] = (array8[k * 4 + 2] = (array8[k * 4 + 3] = 0f));
					}
				}
				ushort[] indices = drawableGeometry.IndexBuffer.Indices;
				uint[] array9 = new uint[indices.Length / 3 * 3];
				for (int l = 0; l < array9.Length; l++)
				{
					array9[l] = indices[l];
				}
				if (array9.Length != 0)
				{
					list.Add(w.AddPrimitive(array3, flag3 ? array4 : null, flag4 ? array5 : null, array9, propMaterials.For(drawableGeometry.ShaderID), (flag5 & flag3) ? array6 : null, array7, array8));
				}
			}
		}
		if (num > 0)
		{
			notes.Add($"{p.Name}: {num} вершин без весов - на корне предмета");
		}
		return list;
	}

	private static byte[] Shrink(byte[] px, int w, int h, out int ow, out int oh)
	{
		while ((w > 1024 || h > 1024) && w >= 2 && h >= 2)
		{
			int num = w / 2;
			int num2 = h / 2;
			byte[] array = new byte[num * num2 * 4];
			for (int i = 0; i < num2; i++)
			{
				for (int j = 0; j < num; j++)
				{
					for (int k = 0; k < 4; k++)
					{
						int num3 = (i * 2 * w + j * 2) * 4 + k;
						int num4 = num3 + w * 4;
						array[(i * num + j) * 4 + k] = (byte)((px[num3] + px[num3 + 4] + px[num4] + px[num4 + 4] + 2) / 4);
					}
				}
			}
			px = array;
			w = num;
			h = num2;
		}
		ow = w;
		oh = h;
		return px;
	}
}
