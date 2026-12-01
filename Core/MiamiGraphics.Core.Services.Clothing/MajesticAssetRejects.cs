using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Clothing;

public static class MajesticAssetRejects
{
	public sealed record Session(string LogFile, DateTime StartedUtc, IReadOnlySet<string> Rejected, bool Aborted, IReadOnlySet<string> MissingOwnRpf);

	public sealed record Reject(ClothingWork Work, IReadOnlyList<string> Files, bool Aborted, DateTime AtUtc);

	private static readonly Regex InvalidLine = new Regex("\\[hooks\\]\\s+Invalid asset\\s+(\\S+)", RegexOptions.CultureInvariant);

	private const string AbortMark = "abort() called";

	private static readonly Regex MissingLine = new Regex("Missing rpf:\\s+\\S*?/(miami_[^/\\s]+\\.rpf)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static string LogsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "majestic-launcher", "Multiplayer", "logs");

	public static IReadOnlyList<Session> RecentSessions(string? logsDir = null, int max = 5, double days = 3.0)
	{
		string path = logsDir ?? LogsDir;
		List<Session> list = new List<Session>();
		try
		{
			if (!Directory.Exists(path))
			{
				return list;
			}
			DateTime since = DateTime.UtcNow.AddDays(0.0 - days);
			foreach (FileInfo item in (from f in new DirectoryInfo(path).GetFiles("client_*.log")
				where f.LastWriteTimeUtc >= since
				orderby f.LastWriteTimeUtc descending
				select f).Take(max))
			{
				Session session = Read(item.FullName, item.CreationTimeUtc);
				if (session != null)
				{
					list.Add(session);
				}
			}
		}
		catch
		{
		}
		return list;
	}

	public static Session? Read(string logFile, DateTime startedUtc)
	{
		try
		{
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			bool aborted = false;
			using FileStream stream = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using StreamReader streamReader = new StreamReader(stream);
			while (true)
			{
				string text = streamReader.ReadLine();
				if (text == null)
				{
					break;
				}
				Match match = InvalidLine.Match(text);
				if (match.Success)
				{
					hashSet.Add(match.Groups[1].Value.Replace('\\', '/'));
					continue;
				}
				Match match2 = MissingLine.Match(text);
				if (match2 != null && match2.Success)
				{
					hashSet2.Add(match2.Groups[1].Value);
				}
				else if (text.Contains("abort() called", StringComparison.Ordinal))
				{
					aborted = true;
				}
			}
			return new Session(logFile, startedUtc, hashSet, aborted, hashSet2);
		}
		catch
		{
			return null;
		}
	}

	public static (IReadOnlyList<string> Files, DateTime AtUtc)? MissingOwn(IEnumerable<ClothingWork> works, IReadOnlyList<Session> sessions)
	{
		List<ClothingWork> list = works.Where((ClothingWork w) => w.Installed).ToList();
		if (list.Count == 0 || sessions.Count == 0)
		{
			return null;
		}
		Session session = sessions[0];
		if (session.StartedUtc < list.Max((ClothingWork w) => w.UpdatedAt.ToUniversalTime()))
		{
			return null;
		}
		List<string> list2 = session.MissingOwnRpf.Where((string f) => f.Equals("miami_clothing.rpf", StringComparison.OrdinalIgnoreCase) || f.Equals("miami_clothing_late.rpf", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list2.Count != 0)
		{
			return (list2, session.StartedUtc);
		}
		return null;
	}

	public static IReadOnlyList<Reject> Find(IEnumerable<ClothingWork> works, IReadOnlyList<Session> sessions)
	{
		List<Reject> list = new List<Reject>();
		foreach (ClothingWork w in works.Where((ClothingWork clothingWork) => clothingWork.Installed && clothingWork.Target != null))
		{
			List<string> source = (from f in new string[1] { w.Target.Ydd }.Concat(w.Target.Alts ?? new List<string>())
				where !string.IsNullOrEmpty(f)
				select w.Target.Folder + "/" + f).ToList();
			foreach (Session item in sessions.Where((Session s) => s.StartedUtc >= w.UpdatedAt.ToUniversalTime()))
			{
				List<string> list2 = source.Where(item.Rejected.Contains).ToList();
				if (list2.Count != 0)
				{
					list.Add(new Reject(w, list2, item.Aborted, item.StartedUtc));
					break;
				}
			}
		}
		return list;
	}
}
