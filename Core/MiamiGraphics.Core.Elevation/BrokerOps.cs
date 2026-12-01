using System;
using System.Collections.Generic;
using MiamiGraphics.Core.PcDiag;

namespace MiamiGraphics.Core.Elevation;

public sealed class BrokerOps
{
	public const int MaxArgLength = 64;

	public const string PcDiagApply = "pcdiag.apply";

	public const string PcDiagRevert = "pcdiag.revert";

	private readonly Dictionary<string, Func<string, BrokerResponse>> _ops;

	public static BrokerOps Default { get; } = new BrokerOps(new Dictionary<string, Func<string, BrokerResponse>>
	{
		["pcdiag.apply"] = (string id) => FromTweak(PcDiagApplier.Apply(id)),
		["pcdiag.revert"] = (string id) => FromTweak(PcDiagApplier.Revert(id))
	});

	public IReadOnlyCollection<string> Names => _ops.Keys;

	public BrokerOps(IReadOnlyDictionary<string, Func<string, BrokerResponse>> ops)
	{
		_ops = new Dictionary<string, Func<string, BrokerResponse>>(ops, StringComparer.Ordinal);
	}

	public BrokerResponse Execute(BrokerRequest? request)
	{
		if ((object)request == null || string.IsNullOrEmpty(request.Op))
		{
			return BrokerResponse.Reject("пустой запрос");
		}
		if (!_ops.TryGetValue(request.Op, out Func<string, BrokerResponse> value))
		{
			return BrokerResponse.Reject("операции нет в списке помощника");
		}
		if (!IsValidArg(request.Arg))
		{
			return BrokerResponse.Reject("негодный аргумент");
		}
		try
		{
			return value(request.Arg);
		}
		catch (Exception ex)
		{
			return new BrokerResponse(Ok: false, ex.Message);
		}
	}

	public static bool IsValidArg(string? arg)
	{
		if (string.IsNullOrEmpty(arg) || arg.Length > 64)
		{
			return false;
		}
		if (arg[0] == '.' || arg.Contains("..", StringComparison.Ordinal))
		{
			return false;
		}
		foreach (char c in arg)
		{
			if ((c < 'a' || c > 'z') && !char.IsAsciiDigit(c) && c != '-' && c != '_' && c != '.')
			{
				return false;
			}
		}
		return true;
	}

	private static BrokerResponse FromTweak(PcDiagApplier.TweakResult r)
	{
		return new BrokerResponse(r.Ok, r.Message, r.RequiresRestart);
	}
}
