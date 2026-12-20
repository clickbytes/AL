using System.Buffers;
using System.Diagnostics;
using System.Text.Json;
using AL.Session.Contracts;

namespace AL.Desktop;

// Serializes a terminal resource snapshot and its sample history as indented JSON (AOT safe, no reflection).
internal static class ResourceSnapshotJson
{
    internal static string Write(TerminalResourceSnapshot? snapshot, IReadOnlyList<TerminalResourceSample> history,
        long? nowTimestamp = null, DateTimeOffset? capturedUtc = null)
    {
        var now = nowTimestamp ?? Stopwatch.GetTimestamp();
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteString("capturedUtc", (capturedUtc ?? DateTimeOffset.UtcNow).ToString("O"));
            if (snapshot is null) json.WriteNull("snapshot");
            else WriteSnapshot(json, snapshot);
            json.WriteStartArray("history");
            foreach (var sample in history) WriteSample(json, sample, now);
            json.WriteEndArray();
            json.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void WriteSnapshot(Utf8JsonWriter json, TerminalResourceSnapshot snapshot)
    {
        json.WriteStartObject("snapshot");
        Reading(json, "requestedCpuBasisPoints", snapshot.RequestedCpuBasisPoints);
        Reading(json, "requestedMemoryBytes", snapshot.RequestedMemoryBytes);
        Reading(json, "requestedProcesses", snapshot.RequestedProcesses);
        Reading(json, "localCpuBasisPoints", snapshot.LocalCpuBasisPoints);
        Reading(json, "localMemoryBytes", snapshot.LocalMemoryBytes);
        Reading(json, "localProcesses", snapshot.LocalProcesses);
        Reading(json, "ancestorCpuBasisPoints", snapshot.AncestorCpuBasisPoints);
        Reading(json, "ancestorMemoryBytes", snapshot.AncestorMemoryBytes);
        Reading(json, "ancestorProcesses", snapshot.AncestorProcesses);
        Reading(json, "totalCpuTime100ns", snapshot.TotalCpuTime100ns);
        Reading(json, "peakJobMemoryBytes", snapshot.PeakJobMemoryBytes);
        Reading(json, "activeProcesses", snapshot.ActiveProcesses);
        Reading(json, "currentJobCommitBytes", snapshot.CurrentJobCommitBytes);
        json.WriteEndObject();
    }

    private static void Reading<T>(Utf8JsonWriter json, string name, ResourceReading<T> reading) where T : struct
    {
        json.WriteStartObject(name);
        json.WriteString("state", reading.State.ToString());
        if (reading.Value is not { } value) json.WriteNull("value");
        else
        {
            json.WritePropertyName("value");
            switch (value)
            {
                case int number: json.WriteNumberValue(number); break;
                case long number: json.WriteNumberValue(number); break;
                case ulong number: json.WriteNumberValue(number); break;
                default: json.WriteStringValue(value.ToString()); break;
            }
        }
        json.WriteEndObject();
    }

    private static void WriteSample(Utf8JsonWriter json, TerminalResourceSample sample, long now)
    {
        json.WriteStartObject();
        json.WriteNumber("timestampMs", (long)(sample.Timestamp * 1000.0 / Stopwatch.Frequency));
        json.WriteNumber("ageMs", (long)Stopwatch.GetElapsedTime(sample.Timestamp, now).TotalMilliseconds);
        Optional(json, "cpuBasisPoints", sample.CpuBasisPoints);
        Optional(json, "commitBytes", sample.CurrentCommitBytes);
        Optional(json, "appliedLimitBasisPoints", sample.AppliedCpuBasisPoints);
        Optional(json, "peakBytes", sample.PeakJobMemoryBytes);
        json.WriteEndObject();
    }

    private static void Optional(Utf8JsonWriter json, string name, int? value)
    {
        if (value is { } number) json.WriteNumber(name, number);
        else json.WriteNull(name);
    }

    private static void Optional(Utf8JsonWriter json, string name, ulong? value)
    {
        if (value is { } number) json.WriteNumber(name, number);
        else json.WriteNull(name);
    }
}
