using System;
using System.Numerics;
using System.Security.Cryptography;

namespace MiamiGraphics.Core.Update;

public static class Ed25519
{
	private readonly record struct Point(BigInteger X, BigInteger Y, BigInteger Z, BigInteger T);

	public const int PublicKeySize = 32;

	public const int SignatureSize = 64;

	private static readonly BigInteger P = BigInteger.Pow(2, 255) - 19;

	private static readonly BigInteger L = BigInteger.Pow(2, 252) + BigInteger.Parse("27742317777372353535851937790883648493");

	private static readonly BigInteger D = Mod(-121665 * Inv(121666));

	private static readonly BigInteger D2 = Mod(2 * D);

	private static readonly BigInteger SqrtM1 = BigInteger.ModPow(2, (P - 1) / 4, P);

	private static readonly Point B = BasePoint();

	private static readonly Point Identity = new Point(0, 1, 1, 0);

	public static bool Verify(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> message, ReadOnlySpan<byte> signature)
	{
		if (publicKey.Length != 32 || signature.Length != 64)
		{
			return false;
		}
		Point? point = Decode(publicKey);
		Point? point2 = Decode(signature.Slice(0, 32));
		if (!point.HasValue || !point2.HasValue)
		{
			return false;
		}
		BigInteger bigInteger = FromLe(signature.Slice(32, signature.Length - 32));
		if (bigInteger >= L)
		{
			return false;
		}
		BigInteger n = HashToScalar(signature.Slice(0, 32), publicKey, message);
		byte[] array = Encode(Mul(B, bigInteger));
		return CryptographicOperations.FixedTimeEquals(right: Encode(Add(point2.Value, Mul(point.Value, n))), left: array);
	}

	public static byte[] PublicKeyFromSeed(ReadOnlySpan<byte> seed)
	{
		BigInteger item = Expand(seed).A;
		return Encode(Mul(B, item));
	}

	public static byte[] Sign(ReadOnlySpan<byte> seed, ReadOnlySpan<byte> message)
	{
		(BigInteger A, byte[] Prefix) tuple = Expand(seed);
		BigInteger item = tuple.A;
		byte[] item2 = tuple.Prefix;
		byte[] array = Encode(Mul(B, item));
		BigInteger bigInteger = Mod(FromLe(SHA512.HashData(Concat(item2, message))), L);
		byte[] array2 = Encode(Mul(B, bigInteger));
		BigInteger bigInteger2 = HashToScalar(array2, array, message);
		BigInteger v = Mod(bigInteger + bigInteger2 * item, L);
		byte[] array3 = new byte[64];
		array2.CopyTo(array3, 0);
		ToLe(v).CopyTo(array3, 32);
		return array3;
	}

	private static (BigInteger A, byte[] Prefix) Expand(ReadOnlySpan<byte> seed)
	{
		if (seed.Length != 32)
		{
			throw new ArgumentException("seed must be 32 bytes", "seed");
		}
		byte[] array = SHA512.HashData(seed);
		array[0] &= 248;
		array[31] &= 127;
		array[31] |= 64;
		return (A: FromLe(array.AsSpan(0, 32)), Prefix: array[32..]);
	}

	private static BigInteger HashToScalar(ReadOnlySpan<byte> r, ReadOnlySpan<byte> a, ReadOnlySpan<byte> m)
	{
		return Mod(FromLe(SHA512.HashData(Concat(r, a, m))), L);
	}

	private static Point Add(Point p, Point q)
	{
		BigInteger bigInteger = Mod((p.Y - p.X) * (q.Y - q.X));
		BigInteger bigInteger2 = Mod((p.Y + p.X) * (q.Y + q.X));
		BigInteger bigInteger3 = Mod(p.T * D2 * q.T);
		BigInteger bigInteger4 = Mod(p.Z * 2 * q.Z);
		BigInteger bigInteger5 = bigInteger2 - bigInteger;
		BigInteger bigInteger6 = bigInteger4 - bigInteger3;
		BigInteger bigInteger7 = bigInteger4 + bigInteger3;
		BigInteger bigInteger8 = bigInteger2 + bigInteger;
		return new Point(Mod(bigInteger5 * bigInteger6), Mod(bigInteger7 * bigInteger8), Mod(bigInteger6 * bigInteger7), Mod(bigInteger5 * bigInteger8));
	}

	private static Point Mul(Point p, BigInteger n)
	{
		Point point = Identity;
		for (int num = (int)n.GetBitLength() - 1; num >= 0; num--)
		{
			point = Add(point, point);
			if (!(n >> num).IsEven)
			{
				point = Add(point, p);
			}
		}
		return point;
	}

	private static byte[] Encode(Point p)
	{
		BigInteger bigInteger = Inv(p.Z);
		BigInteger bigInteger2 = Mod(p.X * bigInteger);
		byte[] array = ToLe(Mod(p.Y * bigInteger));
		if (!bigInteger2.IsEven)
		{
			array[31] |= 128;
		}
		return array;
	}

	private static Point? Decode(ReadOnlySpan<byte> s)
	{
		byte[] array = s.ToArray();
		int sign = array[31] >> 7;
		array[31] &= 127;
		BigInteger bigInteger = FromLe(array);
		if (bigInteger >= P)
		{
			return null;
		}
		BigInteger? bigInteger2 = RecoverX(bigInteger, sign);
		if (!bigInteger2.HasValue)
		{
			return null;
		}
		return new Point(bigInteger2.Value, bigInteger, 1, Mod(bigInteger2.Value * bigInteger));
	}

	private static BigInteger? RecoverX(BigInteger y, int sign)
	{
		BigInteger bigInteger = Mod(y * y);
		BigInteger bigInteger2 = Mod((bigInteger - 1) * Inv(Mod(D * bigInteger + 1)));
		if (bigInteger2.IsZero)
		{
			if (sign != 1)
			{
				return BigInteger.Zero;
			}
			return null;
		}
		BigInteger bigInteger3 = BigInteger.ModPow(bigInteger2, (P + 3) / 8, P);
		if (Mod(bigInteger3 * bigInteger3 - bigInteger2) != 0L)
		{
			bigInteger3 = Mod(bigInteger3 * SqrtM1);
		}
		if (Mod(bigInteger3 * bigInteger3 - bigInteger2) != 0L)
		{
			return null;
		}
		if ((int)(bigInteger3 & 1) != sign)
		{
			bigInteger3 = P - bigInteger3;
		}
		return bigInteger3;
	}

	private static Point BasePoint()
	{
		BigInteger bigInteger = Mod(4 * Inv(5));
		BigInteger value = RecoverX(bigInteger, 0).Value;
		return new Point(value, bigInteger, 1, Mod(value * bigInteger));
	}

	private static BigInteger Mod(BigInteger v)
	{
		return Mod(v, P);
	}

	private static BigInteger Mod(BigInteger v, BigInteger m)
	{
		BigInteger bigInteger = BigInteger.Remainder(v, m);
		if (bigInteger.Sign >= 0)
		{
			return bigInteger;
		}
		return bigInteger + m;
	}

	private static BigInteger Inv(BigInteger v)
	{
		return BigInteger.ModPow(Mod(v), P - 2, P);
	}

	private static BigInteger FromLe(ReadOnlySpan<byte> b)
	{
		return new BigInteger(b, isUnsigned: true);
	}

	private static byte[] ToLe(BigInteger v)
	{
		byte[] array = new byte[32];
		if (!v.TryWriteBytes(array, out var _, isUnsigned: true))
		{
			throw new InvalidOperationException("scalar does not fit 32 bytes");
		}
		return array;
	}

	private static byte[] Concat(params byte[][] parts)
	{
		int num = 0;
		byte[][] array = parts;
		foreach (byte[] array2 in array)
		{
			num += array2.Length;
		}
		byte[] array3 = new byte[num];
		int num2 = 0;
		array = parts;
		foreach (byte[] array4 in array)
		{
			array4.CopyTo(array3, num2);
			num2 += array4.Length;
		}
		return array3;
	}

	private static byte[] Concat(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
	{
		return Concat(a.ToArray(), b.ToArray());
	}

	private static byte[] Concat(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, ReadOnlySpan<byte> c)
	{
		return Concat(a.ToArray(), b.ToArray(), c.ToArray());
	}
}
