#if DEBUG
using System.Diagnostics;
using System.Text.Json;
using Godot;

namespace GrimSpace.Presentation.Dev;

public partial class PerformanceBenchmark : Node
{
	private static readonly Performance.Monitor[] Monitors =
	[
		Performance.Monitor.TimeFps,
		Performance.Monitor.TimeProcess,
		Performance.Monitor.TimePhysicsProcess,
		Performance.Monitor.TimeNavigationProcess,
		Performance.Monitor.MemoryStatic,
		Performance.Monitor.MemoryMessageBufferMax,
		Performance.Monitor.ObjectCount,
		Performance.Monitor.ObjectResourceCount,
		Performance.Monitor.ObjectNodeCount,
		Performance.Monitor.ObjectOrphanNodeCount,
		Performance.Monitor.RenderTotalObjectsInFrame,
		Performance.Monitor.RenderTotalPrimitivesInFrame,
		Performance.Monitor.RenderTotalDrawCallsInFrame,
		Performance.Monitor.RenderVideoMemUsed,
		Performance.Monitor.RenderTextureMemUsed,
		Performance.Monitor.RenderBufferMemUsed,
		Performance.Monitor.PipelineCompilationsCanvas,
		Performance.Monitor.PipelineCompilationsMesh,
		Performance.Monitor.PipelineCompilationsSurface,
		Performance.Monitor.PipelineCompilationsDraw,
		Performance.Monitor.PipelineCompilationsSpecialization,
	];

	private readonly Stopwatch _clock = new();
	private readonly List<double> _frameMilliseconds = [];
	private StreamWriter? _writer;
	private Func<IReadOnlyDictionary<string, double>>? _context;
	private string _phase = "start";
	private long _previousFrame;
	private long _intervalStart;

	public static PerformanceBenchmark? Start(
		Node owner, string experiment, Func<IReadOnlyDictionary<string, double>>? context = null)
	{
		if (!OS.HasFeature("editor") || !OS.GetCmdlineUserArgs().Contains("--performance-benchmark"))
			return null;
		ArgumentNullException.ThrowIfNull(owner);
		if (!owner.IsInsideTree())
			throw new InvalidOperationException("The benchmark owner must be in the scene tree.");
		if (string.IsNullOrWhiteSpace(experiment)
			|| experiment.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_'))
			throw new ArgumentException("Experiment names may contain only ASCII letters, digits, '-' and '_'.", nameof(experiment));

		var directory = ProjectSettings.GlobalizePath("user://benchmarks");
		Directory.CreateDirectory(directory);
		var path = Path.Combine(directory, $"{experiment}-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.jsonl");
		var benchmark = new PerformanceBenchmark
		{
			_writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, System.IO.FileAccess.Write, FileShare.Read)),
			_context = context,
		};
		owner.AddChild(benchmark);
		benchmark.Write(new
		{
			type = "metadata",
			experiment,
			startedUtc = DateTime.UtcNow,
			godotVersion = Engine.GetVersionInfo().ToString(),
			os = OS.GetName(),
			osVersion = OS.GetVersion(),
			cpu = OS.GetProcessorName(),
			gpu = RenderingServer.GetVideoAdapterName(),
			renderer = RenderingServer.GetCurrentRenderingMethod(),
			renderDriver = RenderingServer.GetCurrentRenderingDriverName(),
			viewportWidth = owner.GetViewport().GetVisibleRect().Size.X,
			viewportHeight = owner.GetViewport().GetVisibleRect().Size.Y,
			vsync = DisplayServer.WindowGetVsyncMode().ToString(),
		});
		GD.Print($"Performance benchmark recording: {path}");
		return benchmark;
	}

	public override void _Ready()
	{
		_clock.Start();
		_previousFrame = _intervalStart = _clock.ElapsedTicks;
	}

	public override void _Process(double delta)
	{
		var now = _clock.ElapsedTicks;
		_frameMilliseconds.Add((now - _previousFrame) * 1000.0 / Stopwatch.Frequency);
		_previousFrame = now;
		if (now - _intervalStart >= Stopwatch.Frequency)
			FlushInterval(now);
	}

	public void MarkPhase(string phase)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(phase);
		FlushInterval(_clock.ElapsedTicks);
		_phase = phase;
	}

	public void Stop() => QueueFree();

	public override void _ExitTree()
	{
		if (_writer is null)
			return;
		FlushInterval(_clock.ElapsedTicks);
		_writer.Dispose();
		_writer = null;
	}

	private void FlushInterval(long now)
	{
		if (_frameMilliseconds.Count == 0)
		{
			_intervalStart = now;
			return;
		}
		var monitors = Monitors.ToDictionary(monitor => monitor.ToString(), Performance.GetMonitor);
		Write(new
		{
			type = "sample",
			phase = _phase,
			elapsedSeconds = now / (double)Stopwatch.Frequency,
			intervalSeconds = (now - _intervalStart) / (double)Stopwatch.Frequency,
			frameMilliseconds = _frameMilliseconds,
			monitors,
			context = _context?.Invoke(),
		});
		_frameMilliseconds.Clear();
		_intervalStart = now;
	}

	private void Write<T>(T record)
	{
		var writer = _writer ?? throw new InvalidOperationException("Benchmark is not recording.");
		writer.WriteLine(JsonSerializer.Serialize(record));
		writer.Flush();
	}
}
#endif
