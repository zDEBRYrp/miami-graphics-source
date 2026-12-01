using System;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services.Hud;

public sealed class HudException : Exception
{
	public string Code { get; }

	public HudException(string code, params (string Name, object? Value)[] args)
		: base(Loc.T("error.hudTargetHp." + code, args))
	{
		Code = code;
	}
}
