using System;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxException : Exception
{
	public string Code { get; }

	public FxException(string code, params (string Name, object? Value)[] args)
		: base(Loc.T("error.fxWorkshop." + code, args))
	{
		Code = code;
	}
}
