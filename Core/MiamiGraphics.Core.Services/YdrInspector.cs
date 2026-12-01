using System;
using System.IO;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services;

public static class YdrInspector
{
	public static async Task<string> InspectAndSaveAsync(string ydrPath)
	{
		return await Task.Run(() =>
		{
			StringBuilder sb = new StringBuilder();
			try
			{
				W("File: " + ydrPath);
				W("Size: " + new FileInfo(ydrPath).Length + " bytes");
				byte[] data = File.ReadAllBytes(ydrPath);
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(data);
				Drawable drawable = ydrFile.Drawable;
				if (drawable == null)
				{
					W("DRAWABLE NULL");
					SaveReport(ydrPath, sb);
					return ydrPath + ".inspect.txt";
				}
				H("DRAWABLE");
				W("Name: " + (drawable.Name ?? "<null>"));
				W("BoundingSphereRadius: " + drawable.BoundingSphereRadius);
				W("Has Skeleton: " + (drawable.Skeleton != null) + ((drawable.Skeleton != null) ? (" (bones=" + (drawable.Skeleton.Bones?.Items?.Length).GetValueOrDefault() + ")") : ""));
				W("LightAttributes: " + (drawable.LightAttributes?.data_items?.Length).GetValueOrDefault());
				H("LOD MODELS");
				W("High: " + (drawable.DrawableModels?.High?.Length).GetValueOrDefault());
				W("Med:  " + (drawable.DrawableModels?.Med?.Length).GetValueOrDefault());
				W("Low:  " + (drawable.DrawableModels?.Low?.Length).GetValueOrDefault());
				W("VLow: " + (drawable.DrawableModels?.VLow?.Length).GetValueOrDefault());
				H("EMBEDDED TEXTURES");
				Texture[] array = (drawable.ShaderGroup?.TextureDictionary)?.Textures?.data_items;
				W("Count: " + (array?.Length ?? 0));
				if (array != null)
				{
					Texture[] array2 = array;
					foreach (Texture texture in array2)
					{
						W($"  {texture.Name,-50} {texture.Width}x{texture.Height} fmt={texture.Format} mips={texture.Levels}");
					}
				}
				H("SHADERS");
				ShaderFX[] array3 = drawable.ShaderGroup?.Shaders?.data_items;
				W("Count: " + (array3?.Length ?? 0));
				if (array3 != null)
				{
					for (int j = 0; j < array3.Length; j++)
					{
						ShaderFX shaderFX = array3[j];
						W("");
						W($"[Shader {j}] Name='{shaderFX.Name}' FileName='{shaderFX.FileName}' RenderBucket={shaderFX.RenderBucket}");
						ShaderParametersBlock parametersList = shaderFX.ParametersList;
						if (parametersList == null)
						{
							W("  ParametersList=null");
						}
						else
						{
							W("  Params (" + (parametersList.Parameters?.Length ?? 0) + "):");
							if (parametersList.Parameters != null && parametersList.Hashes != null)
							{
								for (int k = 0; k < parametersList.Parameters.Length; k++)
								{
									ShaderParameter shaderParameter = parametersList.Parameters[k];
									string text = ((k < parametersList.Hashes.Length) ? parametersList.Hashes[k].ToString() : "?");
									string text2;
									if (shaderParameter?.Data is TextureBase textureBase)
									{
										text2 = "Texture name='" + (textureBase.Name ?? "<null>") + "' nameHash=" + textureBase.NameHash;
									}
									else if (!(shaderParameter?.Data is Vector4[] array4))
									{
										text2 = ((shaderParameter?.Data is Vector4 vector) ? ("Vector4 (" + vector.X + "," + vector.Y + "," + vector.Z + "," + vector.W + ")") : ((shaderParameter == null || shaderParameter.Data == null) ? "<null>" : shaderParameter.Data.GetType().Name));
									}
									else
									{
										text2 = "Vector4[" + array4.Length + "]";
										if (array4.Length != 0)
										{
											text2 = text2 + " first=(" + array4[0].X + "," + array4[0].Y + "," + array4[0].Z + "," + array4[0].W + ")";
										}
									}
									W("    [" + k + "] hash=" + text + " -> " + text2);
								}
							}
						}
					}
				}
				H("GEOMETRY (High LOD)");
				DrawableModel[] array5 = drawable.DrawableModels?.High;
				if (array5 != null)
				{
					for (int l = 0; l < array5.Length; l++)
					{
						DrawableModel drawableModel = array5[l];
						W("");
						W("[Model " + l + "] Geoms=" + (drawableModel.Geometries?.Length ?? 0) + " HasSkin=" + drawableModel.HasSkin);
						if (drawableModel.Geometries != null)
						{
							for (int m = 0; m < drawableModel.Geometries.Length; m++)
							{
								DrawableGeometry drawableGeometry = drawableModel.Geometries[m];
								W($"  [Geom {m}] ShaderID={drawableGeometry.ShaderID} Verts={drawableGeometry.VertexData?.VertexCount ?? 0} Indices={(drawableGeometry.IndexBuffer?.Indices?.Length).GetValueOrDefault()} Stride={drawableGeometry.VertexData?.VertexStride ?? 0}");
							}
						}
					}
				}
			}
			catch (Exception ex)
			{
				W("");
				W("!!! EXCEPTION !!!");
				W(ex.ToString());
			}
			SaveReport(ydrPath, sb);
			return ydrPath + ".inspect.txt";
			void H(string s)
			{
				W("");
				W("=== " + s + " ===");
			}
			void W(string s)
			{
				sb.AppendLine(s);
			}
		});
	}

	private static void SaveReport(string ydrPath, StringBuilder sb)
	{
		File.WriteAllText(ydrPath + ".inspect.txt", sb.ToString());
	}
}
