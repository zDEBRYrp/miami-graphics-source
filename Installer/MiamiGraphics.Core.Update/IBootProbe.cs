namespace MiamiGraphics.Core.Update;

public interface IBootProbe
{
	int? ExitCode { get; }

	(bool Alive, bool Responding) Observe();

	BootTrial.BootOk? ReadBootOk();

	void KillNew();
}
