using System;
using System.Runtime.CompilerServices;
using System.Threading;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Native;

public static class NativeCodecs
{
	private sealed class Undo : IDisposable
	{
		private bool _done;

		public void Dispose()
		{
			if (!_done)
			{
				_done = true;
				_suppress.Value--;
			}
		}
	}

	private static readonly Lazy<bool> _tex = new Lazy<bool>(() => Flag("MG_NATIVE_TEX"));

	private static readonly Lazy<bool> _zip = new Lazy<bool>(() => Flag("MG_NATIVE_ZIP"));

	private static readonly AsyncLocal<int> _suppress = new AsyncLocal<int>();

	public static bool Textures
	{
		get
		{
			if (_tex.Value && _suppress.Value == 0)
			{
				return MgNative.Available;
			}
			return false;
		}
	}

	public static bool Deflate
	{
		get
		{
			if (_zip.Value && _suppress.Value == 0)
			{
				return MgNative.Available;
			}
			return false;
		}
	}

	public static IDisposable Suppress()
	{
		_suppress.Value++;
		return new Undo();
	}

	private static bool Flag(string name)
	{
		bool flag;
		switch (Environment.GetEnvironmentVariable(name))
		{
		case "0":
		case "false":
		case "off":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		return !flag;
	}

	[ModuleInitializer]
	internal static void InstallHooks()
	{
		if (_zip.Value)
		{
			ResourceBuilder.CompressHook = (byte[] data) => MgNative.TryDeflate(data, 6);
		}
	}

	public static BcFormat? FromCodeWalker(TextureFormat f)
	{
		return f switch
		{
			TextureFormat.D3DFMT_DXT1 => (BcFormat?)BcFormat.Bc1, 
			TextureFormat.D3DFMT_DXT3 => BcFormat.Bc2, 
			TextureFormat.D3DFMT_DXT5 => BcFormat.Bc3, 
			TextureFormat.D3DFMT_ATI1 => BcFormat.Bc4, 
			TextureFormat.D3DFMT_ATI2 => BcFormat.Bc5, 
			TextureFormat.D3DFMT_BC7 => BcFormat.Bc7, 
			_ => null, 
		};
	}
}
