using System;

namespace MiamiGraphics.Core.Services.OptLayers;

public sealed class OptLayerException : Exception
{
	public OptLayerError Code { get; }

	public string Subject { get; }

	public OptLayerException(OptLayerError code, string subject, string? detail = null)
		: base($"{code}: {subject}{((detail == null) ? "" : (" - " + detail))}")
	{
		Code = code;
		Subject = subject;
	}
}
