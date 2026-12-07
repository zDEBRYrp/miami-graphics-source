using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace MiamiGraphics.Installer.Services;

internal static class BundleCheck
{
	public enum Verdict
	{
		Ok,
		Damaged,
		Unknown
	}

	private sealed class Sha256 : IDisposable
	{
		private nint _alg;

		private nint _hash;

		public Sha256()
		{
			Check(BCryptOpenAlgorithmProvider(out _alg, "SHA256", null, 0u), "open");
			Check(BCryptCreateHash(_alg, out _hash, IntPtr.Zero, 0u, IntPtr.Zero, 0u, 0u), "create");
		}

		public void Append(byte[] data, int count)
		{
			Check(BCryptHashData(_hash, data, (uint)count, 0u), "data");
		}

		public void Finish(byte[] digest32)
		{
			Check(BCryptFinishHash(_hash, digest32, 32u, 0u), "finish");
		}

		public void Dispose()
		{
			if (_hash != IntPtr.Zero)
			{
				BCryptDestroyHash(_hash);
				_hash = IntPtr.Zero;
			}
			if (_alg != IntPtr.Zero)
			{
				BCryptCloseAlgorithmProvider(_alg, 0u);
				_alg = IntPtr.Zero;
			}
		}

		private static void Check(int status, string what)
		{
			if (status != 0)
			{
				throw new InvalidOperationException($"bcrypt {what}: 0x{status:X8}");
			}
		}

		[DllImport("bcrypt.dll", CharSet = CharSet.Unicode)]
		private static extern int BCryptOpenAlgorithmProvider(out nint phAlgorithm, string pszAlgId, string? pszImplementation, uint dwFlags);

		[DllImport("bcrypt.dll")]
		private static extern int BCryptCreateHash(nint hAlgorithm, out nint phHash, nint pbHashObject, uint cbHashObject, nint pbSecret, uint cbSecret, uint dwFlags);

		[DllImport("bcrypt.dll")]
		private static extern int BCryptHashData(nint hHash, byte[] pbInput, uint cbInput, uint dwFlags);

		[DllImport("bcrypt.dll")]
		private static extern int BCryptFinishHash(nint hHash, byte[] pbOutput, uint cbOutput, uint dwFlags);

		[DllImport("bcrypt.dll")]
		private static extern int BCryptDestroyHash(nint hHash);

		[DllImport("bcrypt.dll")]
		private static extern int BCryptCloseAlgorithmProvider(nint hAlgorithm, uint dwFlags);
	}

	private static readonly byte[] SignatureXored = new byte[32]
	{
		209, 72, 88, 227, 48, 59, 122, 98, 40, 33,
		201, 88, 78, 141, 250, 104, 73, 175, 227, 188,
		181, 244, 105, 66, 180, 97, 119, 148, 126, 233,
		48, 244
	};

	private const int SearchLimit = 33554432;

	private const int ManifestLimit = 8388608;

	private const int Chunk = 1048576;

	public static Verdict Run(string exePath, out string detail)
	{
		long tickCount = Environment.TickCount64;
		try
		{
			using FileStream fileStream = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
			byte[] array = new byte[1048576];
			long num = FindHeaderOffset(fileStream, array);
			if (num < 0)
			{
				detail = "bundle signature not found";
				return Verdict.Unknown;
			}
			if (num <= 0 || num >= fileStream.Length)
			{
				detail = $"bundle header offset {num} outside file of {fileStream.Length} B";
				return Verdict.Damaged;
			}
			if (fileStream.Length - num > 8388608)
			{
				detail = $"{fileStream.Length - num} B after bundle header";
				return Verdict.Unknown;
			}
			byte[] array2 = new byte[(int)(fileStream.Length - num)];
			fileStream.Position = num;
			ReadExactly(fileStream, array2, array2.Length);
			int p = 0;
			uint num2 = U32(array2, ref p);
			uint value = U32(array2, ref p);
			int num3 = (int)U32(array2, ref p);
			if (num2 != 6)
			{
				detail = $"bundle format {num2}.{value}";
				return Verdict.Unknown;
			}
			string text = Str(array2, ref p);
			p += 40;
			if (num3 <= 0 || num3 > 100000 || text.Length == 0)
			{
				detail = $"manifest: {num3} files, id '{text}'";
				return Verdict.Unknown;
			}
			(long, long, string)[] array3 = new (long, long, string)[num3];
			for (int i = 0; i < num3; i++)
			{
				long num4 = I64(array2, ref p);
				long num5 = I64(array2, ref p);
				long num6 = I64(array2, ref p);
				p++;
				string text2 = Str(array2, ref p);
				if (num6 != 0L)
				{
					detail = text2 + " is compressed";
					return Verdict.Unknown;
				}
				if (num4 < 0 || num5 < 0 || num4 + num5 > num)
				{
					detail = $"{text2}: {num4}+{num5} outside bundle";
					return Verdict.Damaged;
				}
				array3[i] = (num4, num5, text2);
			}
			// Modern .NET SDKs may generate bundle IDs that are not content hashes.
			// The manifest ranges have been checked, but such an ID cannot verify content.
			if (text.Length != 32)
			{
				detail = $"bundle ID format not supported for content verification ({num3} files)";
				return Verdict.Unknown;
			}
			using Sha256 sha = new Sha256();
			byte[] array4 = new byte[32];
			StringBuilder stringBuilder = new StringBuilder();
			int num7 = 0;
			(long, long, string)[] array5 = array3;
			for (int j = 0; j < array5.Length; j++)
			{
				var (position, num8, text3) = array5[j];
				using Sha256 sha2 = new Sha256();
				fileStream.Position = position;
				long num9 = num8;
				bool flag = true;
				while (num9 > 0)
				{
					int num10 = (int)Math.Min(num9, array.Length);
					ReadExactly(fileStream, array, num10);
					if (flag && num10 >= 2 && IsPeName(text3) && (array[0] != 77 || array[1] != 90) && num7++ < 5)
					{
						stringBuilder.Append((stringBuilder.Length > 0) ? ", " : "").Append(text3);
					}
					flag = false;
					sha2.Append(array, num10);
					num9 -= num10;
				}
				sha2.Finish(array4);
				sha.Append(array4, array4.Length);
			}
			sha.Finish(array4);
			string text4 = Convert.ToBase64String(array4).Substring(12).Replace('/', '_');
			long value2 = num / 1048576;
			if (string.Equals(text4, text, StringComparison.Ordinal))
			{
				detail = $"{num3} files, {value2} MB, {Environment.TickCount64 - tickCount} ms";
				return Verdict.Ok;
			}
			detail = $"bundle id {text}, content gives {text4} ({num3} files, {Environment.TickCount64 - tickCount} ms)" + ((num7 > 0) ? ($"; no PE header: {stringBuilder}" + ((num7 > 5) ? $" and {num7 - 5} more" : "")) : "");
			return Verdict.Damaged;
		}
		catch (EndOfStreamException ex)
		{
			detail = "file shorter than its manifest: " + ex.Message;
			return Verdict.Damaged;
		}
		catch (Exception ex2) when (StartupError.IsBrokenAssembly(ex2))
		{
			detail = "check itself failed: " + StartupError.Describe(ex2);
			return Verdict.Damaged;
		}
		catch (Exception ex3)
		{
			detail = ex3.GetType().Name + ": " + ex3.Message;
			return Verdict.Unknown;
		}
	}

	private static bool IsPeName(string name)
	{
		if (!name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
		{
			return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static long FindHeaderOffset(FileStream fs, byte[] buf)
	{
		byte[] array = new byte[SignatureXored.Length];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = (byte)(SignatureXored[i] ^ 0x5A);
		}
		byte[] array2 = new byte[buf.Length + 40];
		int num = 0;
		long num2 = 0L;
		fs.Position = 0L;
		while (num2 + num < Math.Min(fs.Length, 33554432L))
		{
			int num3 = fs.Read(array2, num, array2.Length - num);
			if (num3 <= 0)
			{
				break;
			}
			num += num3;
			int num4 = IndexOf(array2, num, array);
			if (num4 >= 0)
			{
				if (num4 < 8)
				{
					return -1L;
				}
				int p = num4 - 8;
				return I64(array2, ref p);
			}
			int num5 = Math.Max(0, num - 40);
			Buffer.BlockCopy(array2, num5, array2, 0, num - num5);
			num2 += num5;
			num -= num5;
		}
		return -1L;
	}

	private static int IndexOf(byte[] hay, int length, byte[] needle)
	{
		int num = length - needle.Length;
		byte b = needle[0];
		for (int i = 0; i <= num; i++)
		{
			if (hay[i] == b)
			{
				int j;
				for (j = 1; j < needle.Length && hay[i + j] == needle[j]; j++)
				{
				}
				if (j == needle.Length)
				{
					return i;
				}
			}
		}
		return -1;
	}

	private static void ReadExactly(FileStream fs, byte[] buf, int count)
	{
		int num;
		for (int i = 0; i < count; i += num)
		{
			num = fs.Read(buf, i, count - i);
			if (num <= 0)
			{
				throw new EndOfStreamException($"{i} of {count} B at {fs.Position}");
			}
		}
	}

	private static uint U32(byte[] b, ref int p)
	{
		if (p + 4 > b.Length)
		{
			throw new FormatException("manifest truncated");
		}
		int result = b[p] | (b[p + 1] << 8) | (b[p + 2] << 16) | (b[p + 3] << 24);
		p += 4;
		return (uint)result;
	}

	private static long I64(byte[] b, ref int p)
	{
		uint num = U32(b, ref p);
		return (long)(((ulong)U32(b, ref p) << 32) | num);
	}

	private static string Str(byte[] b, ref int p)
	{
		int num = 0;
		int num2 = 0;
		while (true)
		{
			if (p >= b.Length || num2 > 28)
			{
				throw new FormatException("manifest truncated");
			}
			byte b2 = b[p++];
			num |= (b2 & 0x7F) << num2;
			if (b2 < 128)
			{
				break;
			}
			num2 += 7;
		}
		if (num < 0 || p + num > b.Length)
		{
			throw new FormatException("manifest truncated");
		}
		string result = Encoding.UTF8.GetString(b, p, num);
		p += num;
		return result;
	}
}
