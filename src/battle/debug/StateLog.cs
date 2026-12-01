using System.Text;
using GrimSpace.Battle.Presentation;
using GrimSpace.Core.Log;

namespace GrimSpace.Battle.Debug;

public static class StateLog
{
	public static void LogActionLog(int turnNumber, IReadOnlyList<ActionLog.Entry> entries)
	{
		if (entries.Count == 0)
			return;

		var log = new StringBuilder($"=== Turn {turnNumber} action log ===\n");
		foreach (var entry in entries)
		{
			log.AppendLine($"  {entry.Title}");
			foreach (var metadata in entry.Metadata)
				log.AppendLine($"    {metadata}");
		}
		GameLog.Log(log.ToString().TrimEnd());
	}
}
