using System;
using System.Collections.Generic;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public static class PedTangents
{
	internal const float WSign = -1f;

	public static Vector4[] Compute(IReadOnlyList<Vector3> pos, IReadOnlyList<Vector3> nrm, IReadOnlyList<Vector2> uv, IReadOnlyList<int> idx)
	{
		int count = pos.Count;
		Vector3[] array = new Vector3[count];
		Vector3[] array2 = new Vector3[count];
		for (int i = 0; i + 2 < idx.Count; i += 3)
		{
			int num = idx[i];
			int num2 = idx[i + 1];
			int num3 = idx[i + 2];
			Vector3 vector = pos[num2] - pos[num];
			Vector3 vector2 = pos[num3] - pos[num];
			float num4 = uv[num2].X - uv[num].X;
			float num5 = uv[num2].Y - uv[num].Y;
			float num6 = uv[num3].X - uv[num].X;
			float num7 = uv[num3].Y - uv[num].Y;
			float num8 = num4 * num7 - num6 * num5;
			if (!(Math.Abs(num8) < 1E-12f))
			{
				float num9 = 1f / num8;
				Vector3 vector3 = (vector * num7 - vector2 * num5) * num9;
				Vector3 vector4 = (vector2 * num4 - vector * num6) * num9;
				float num10 = Vector3.Cross(vector, vector2).Length();
				if (vector3.LengthSquared() > 0f)
				{
					vector3 = Vector3.Normalize(vector3) * num10;
				}
				if (vector4.LengthSquared() > 0f)
				{
					vector4 = Vector3.Normalize(vector4) * num10;
				}
				array[num] += vector3;
				array[num2] += vector3;
				array[num3] += vector3;
				array2[num] += vector4;
				array2[num2] += vector4;
				array2[num3] += vector4;
			}
		}
		Vector4[] array3 = new Vector4[count];
		for (int j = 0; j < count; j++)
		{
			Vector3 vector5 = ((nrm[j].LengthSquared() > 1E-12f) ? Vector3.Normalize(nrm[j]) : Vector3.UnitZ);
			Vector3 value = array[j] - vector5 * Vector3.Dot(vector5, array[j]);
			if (value.LengthSquared() < 1E-12f)
			{
				value = AnyPerpendicular(vector5);
			}
			value = Vector3.Normalize(value);
			float num11 = ((Vector3.Dot(Vector3.Cross(vector5, value), array2[j]) < 0f) ? (-1f) : 1f);
			array3[j] = new Vector4(value, num11 * -1f);
		}
		return array3;
	}

	private static Vector3 AnyPerpendicular(Vector3 n)
	{
		Vector3 right = ((Math.Abs(n.X) < 0.9f) ? Vector3.UnitX : Vector3.UnitY);
		return Vector3.Normalize(Vector3.Cross(n, right));
	}
}
