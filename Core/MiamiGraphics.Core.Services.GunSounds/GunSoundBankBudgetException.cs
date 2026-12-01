using System;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundBankBudgetException : InvalidOperationException
{
	public string Container { get; }

	public int Bytes { get; }

	public long Limit { get; }

	public GunSoundBankBudgetException(string container, int bytes, long limit)
		: base(Loc.T("error.gunSounds.bankOverBudget", ("bank", container), ("bytes", bytes.ToString("N0")), ("limit", limit.ToString("N0"))))
	{
		Container = container;
		Bytes = bytes;
		Limit = limit;
	}
}
