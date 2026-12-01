using System;
using System.Collections.Generic;
using System.Linq;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

internal sealed class PedVestFit
{
	private sealed class Shell
	{
		public Vector3[] A = Array.Empty<Vector3>();

		public Vector3[] E1 = Array.Empty<Vector3>();

		public Vector3[] E2 = Array.Empty<Vector3>();

		public Vector3[] Verts = Array.Empty<Vector3>();

		public float ZMin;

		public float ZMax;

		public float YMid;
	}

	public const float Gap = 0.004f;

	public const float MaxTuck = 0.05f;

	public const float SideMargin = 0.015f;

	public const float MaxPush = 0.025f;

	public const float Blend = 0.03f;

	public const float BodyGap = 0.005f;

	private const float SliceHalf = 0.02f;

	private readonly List<Shell> _shells = new List<Shell>();

	private readonly List<Shell> _body = new List<Shell>();

	public int Count => _shells.Count;

	public void Add(Drawable vest)
	{
		Shell shell = ShellOf(vest);
		if (shell != null)
		{
			_shells.Add(shell);
		}
	}

	public void AddBody(Drawable body)
	{
		Shell shell = ShellOf(body);
		if (shell != null)
		{
			_body.Add(shell);
		}
	}

	private static Shell? ShellOf(Drawable d)
	{
		List<Vector3> list = new List<Vector3>();
		List<Vector3> list2 = new List<Vector3>();
		List<Vector3> list3 = new List<Vector3>();
		List<Vector3> list4 = new List<Vector3>();
		foreach (DrawableGeometry item in (d.DrawableModels?.High ?? Array.Empty<DrawableModel>()).SelectMany((DrawableModel m) => m.Geometries ?? Array.Empty<DrawableGeometry>()))
		{
			VertexData vertexData = item.VertexData;
			ushort[] array = item.IndexBuffer?.Indices;
			if (vertexData != null && array != null)
			{
				for (int num = 0; num < vertexData.VertexCount; num++)
				{
					list4.Add(vertexData.GetVector3(num, 0));
				}
				for (int num2 = 0; num2 + 2 < array.Length; num2 += 3)
				{
					Vector3 vector = vertexData.GetVector3(array[num2], 0);
					Vector3 vector2 = vertexData.GetVector3(array[num2 + 1], 0);
					Vector3 vector3 = vertexData.GetVector3(array[num2 + 2], 0);
					list.Add(vector);
					list2.Add(vector2 - vector);
					list3.Add(vector3 - vector);
				}
			}
		}
		if (list.Count == 0)
		{
			return null;
		}
		return new Shell
		{
			A = list.ToArray(),
			E1 = list2.ToArray(),
			E2 = list3.ToArray(),
			Verts = list4.ToArray(),
			ZMin = list4.Min((Vector3 v) => v.Z),
			ZMax = list4.Max((Vector3 v) => v.Z),
			YMid = (list4.Min((Vector3 v) => v.Y) + list4.Max((Vector3 v) => v.Y)) / 2f
		};
	}

	public Vector3 Tuck(Vector3 p, out bool moved)
	{
		moved = false;
		float num = float.MaxValue;
		Vector3 vector = default;
		Vector3 vector2 = default;
		foreach (Shell shell in _shells)
		{
			if (p.Z <= shell.ZMin || p.Z >= shell.ZMax)
			{
				continue;
			}
			float num2 = 0f;
			Vector3[] verts = shell.Verts;
			for (int i = 0; i < verts.Length; i++)
			{
				Vector3 vector3 = verts[i];
				if (Math.Abs(vector3.Z - p.Z) < 0.02f)
				{
					num2 = Math.Max(num2, Math.Abs(vector3.X));
				}
			}
			if (Math.Abs(p.X) > num2 - 0.015f)
			{
				continue;
			}
			Vector3 vector4 = new Vector3(0f, shell.YMid, p.Z);
			if (p.Y > vector4.Y)
			{
				continue;
			}
			Vector3 vector5 = p - vector4;
			float num3 = vector5.Length();
			if (num3 < 0.0001f)
			{
				continue;
			}
			vector5 /= num3;
			var (num4, num5) = Hits(shell, vector4, vector5);
			if (num4 != float.MaxValue && !(num3 <= num5 - 0.004f) && !(num3 - num5 > 0.05f))
			{
				float num6 = Math.Max(num4 - 0.004f, Floor(vector4, vector5, num3));
				if (!(num6 >= num3 - 0.0001f) && !(num3 - num6 > 0.025f) && num6 < num)
				{
					num = num6;
					vector = vector4;
					vector2 = vector5;
				}
			}
		}
		if (num == float.MaxValue)
		{
			return p;
		}
		moved = true;
		return vector + vector2 * Math.Max(0.01f, num);
	}

	public Dictionary<Vector3, Vector3> Plan(Drawable top, out int moved)
	{
		HashSet<Vector3> hashSet = new HashSet<Vector3>();
		foreach (DrawableGeometry item3 in (top.DrawableModels?.High ?? Array.Empty<DrawableModel>()).SelectMany((DrawableModel m) => m.Geometries ?? Array.Empty<DrawableGeometry>()))
		{
			for (int num = 0; num < (item3.VertexData?.VertexCount ?? 0); num++)
			{
				hashSet.Add(item3.VertexData.GetVector3(num, 0));
			}
		}
		List<(Vector3, Vector3)> list = new List<(Vector3, Vector3)>();
		foreach (Vector3 item4 in hashSet)
		{
			Vector3 vector = Tuck(item4, out var moved2);
			if (moved2)
			{
				list.Add((item4, vector - item4));
			}
		}
		moved = list.Count;
		Dictionary<Vector3, Vector3> dictionary = new Dictionary<Vector3, Vector3>();
		if (list.Count == 0)
		{
			return dictionary;
		}
		float num2 = 0.0009f;
		foreach (Vector3 item5 in hashSet)
		{
			Vector3 vector2 = Vector3.Zero;
			float num3 = 0f;
			foreach (var item6 in list)
			{
				Vector3 item = item6.Item1;
				Vector3 item2 = item6.Item2;
				float num4 = Vector3.DistanceSquared(item, item5);
				if (!(num4 >= num2))
				{
					float num5 = 1f - num4 / num2;
					num5 *= num5;
					float num6 = item2.Length() * num5;
					if (num6 > num3)
					{
						num3 = num6;
						vector2 = item2 * num5;
					}
				}
			}
			if (num3 > 1E-05f)
			{
				dictionary[item5] = AboveBody(item5, item5 + vector2);
			}
		}
		return dictionary;
	}

	private float Floor(Vector3 org, Vector3 dir, float len)
	{
		float num = 0f;
		foreach (Shell item in _body)
		{
			for (int i = 0; i < item.A.Length; i++)
			{
				float num2 = Hit(item, i, org, dir);
				if (!(num2 <= 0f) && !(num2 > len + 0.005f))
				{
					Vector3 vector = Vector3.Cross(item.E1[i], item.E2[i]);
					float num3 = vector.Length();
					float val = ((num3 > 1E-12f) ? Math.Abs(Vector3.Dot(vector / num3, dir)) : 1f);
					float num4 = num2 + Math.Min(0.02f, 0.005f / Math.Max(0.25f, val));
					if (num4 > num)
					{
						num = num4;
					}
				}
			}
		}
		return num;
	}

	private Vector3 AboveBody(Vector3 p, Vector3 q)
	{
		if (_body.Count == 0 || _shells.Count == 0)
		{
			return q;
		}
		Vector3 vector = new Vector3(0f, _shells[0].YMid, p.Z);
		Vector3 vector2 = p - vector;
		float num = vector2.Length();
		if (num < 0.0001f)
		{
			return q;
		}
		vector2 /= num;
		float num2 = Floor(vector, vector2, num);
		if (num2 >= num)
		{
			return p;
		}
		if (!(Vector3.Dot(q - vector, vector2) < num2))
		{
			return q;
		}
		return vector + vector2 * num2;
	}

	private static (float Near, float Far) Hits(Shell s, Vector3 o, Vector3 d)
	{
		float num = float.MaxValue;
		float num2 = float.MinValue;
		for (int i = 0; i < s.A.Length; i++)
		{
			float num3 = Hit(s, i, o, d);
			if (!(num3 <= 0f))
			{
				if (num3 < num)
				{
					num = num3;
				}
				if (num3 > num2)
				{
					num2 = num3;
				}
			}
		}
		return (Near: num, Far: num2);
	}

	private static float Hit(Shell s, int i, Vector3 o, Vector3 d)
	{
		Vector3 vector = s.E1[i];
		Vector3 vector2 = s.E2[i];
		Vector3 right = Vector3.Cross(d, vector2);
		float num = Vector3.Dot(vector, right);
		if (Math.Abs(num) < 1E-12f)
		{
			return -1f;
		}
		float num2 = 1f / num;
		Vector3 left = o - s.A[i];
		float num3 = num2 * Vector3.Dot(left, right);
		if (num3 < 0f || num3 > 1f)
		{
			return -1f;
		}
		Vector3 right2 = Vector3.Cross(left, vector);
		float num4 = num2 * Vector3.Dot(d, right2);
		if (num4 < 0f || num3 + num4 > 1f)
		{
			return -1f;
		}
		return num2 * Vector3.Dot(vector2, right2);
	}
}
