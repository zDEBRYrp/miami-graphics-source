using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.Native;
using SharpDX;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class GunsmithPrimary
{
	public const string ExtrudeFlag = "gunsmith_extrude";

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	private static string? _rootOverride;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_gunsmith_primary");

	public static bool TryExtrude(byte[] bgra, int w, int h, float widthM, float depthM, out ExtrudeService.Mesh? mesh)
	{
		mesh = null;
		if (!CorePrimary.On("gunsmith_extrude"))
		{
			return false;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		string text = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				CorePrimary.Log("gunsmith_extrude", "gunsmith.extrude", "unavailable", CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason), stopwatch.ElapsedMilliseconds, null, mgCoreLoadResult.Message);
				return false;
			}
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, "in.bgra");
			File.WriteAllBytes(text2, bgra);
			string text3 = Path.Combine(text, "mesh.mgex");
			using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(Timeout);
			MgCoreResult result;
			try
			{
				result = core.RunAsync("gunsmith.extrude", new Dictionary<string, object>
				{
					["bgra"] = text2,
					["width"] = w,
					["height"] = h,
					["width_m"] = widthM,
					["depth_m"] = depthM,
					["out"] = text3
				}, null, cancellationTokenSource.Token).GetAwaiter().GetResult();
			}
			catch (OperationCanceledException)
			{
				CorePrimary.Log("gunsmith_extrude", "gunsmith.extrude", "refused", "gunsmith.timeout", stopwatch.ElapsedMilliseconds);
				return false;
			}
			if (!result.Ok)
			{
				CorePrimary.Log("gunsmith_extrude", "gunsmith.extrude", "refused", result.Error?.Key ?? $"core.code_{result.Code}", stopwatch.ElapsedMilliseconds, null, result.Error?.Message);
				return false;
			}
			if (result.Result.TryGetProperty("mesh", out var value) && value.ValueKind == JsonValueKind.True)
			{
				mesh = ReadMgex(File.ReadAllBytes(text3));
				if (mesh == null)
				{
					CorePrimary.Log("gunsmith_extrude", "gunsmith.extrude", "refused", "gunsmith.bad_output", stopwatch.ElapsedMilliseconds);
					return false;
				}
			}
			CorePrimary.Log("gunsmith_extrude", "gunsmith.extrude", "core", null, stopwatch.ElapsedMilliseconds);
			return true;
		}
		catch (Exception ex2)
		{
			mesh = null;
			CorePrimary.Log("gunsmith_extrude", "gunsmith.extrude", "error", "gunsmith.primary_exception", stopwatch.ElapsedMilliseconds, null, ex2.GetType().Name + ": " + ex2.Message);
			return false;
		}
		finally
		{
			try
			{
				if (Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	internal static ExtrudeService.Mesh? ReadMgex(byte[] b)
	{
		if (b.Length < 16 || b[0] != 77 || b[1] != 71 || b[2] != 69 || b[3] != 88)
		{
			return null;
		}
		using BinaryReader binaryReader = new BinaryReader(new MemoryStream(b));
		binaryReader.ReadUInt32();
		if (binaryReader.ReadUInt32() != 1)
		{
			return null;
		}
		long num = binaryReader.ReadUInt32();
		long num2 = binaryReader.ReadUInt32();
		if (b.LongLength != 16 + num * 32 + num2 * 2)
		{
			return null;
		}
		ExtrudeService.Mesh mesh = new ExtrudeService.Mesh();
		for (long num3 = 0L; num3 < num; num3++)
		{
			mesh.Positions.Add(new Vector3(binaryReader.ReadSingle(), binaryReader.ReadSingle(), binaryReader.ReadSingle()));
			mesh.Normals.Add(new Vector3(binaryReader.ReadSingle(), binaryReader.ReadSingle(), binaryReader.ReadSingle()));
			mesh.UVs.Add(new Vector2(binaryReader.ReadSingle(), binaryReader.ReadSingle()));
		}
		for (long num4 = 0L; num4 < num2; num4++)
		{
			ushort num5 = binaryReader.ReadUInt16();
			if (num5 >= num)
			{
				return null;
			}
			mesh.Indices.Add(num5);
		}
		return mesh;
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null)
	{
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromSeconds(30.0);
	}
}
