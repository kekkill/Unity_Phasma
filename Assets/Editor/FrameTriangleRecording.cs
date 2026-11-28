using Unity.Profiling;
using UnityEditor;
using UnityEngine;

internal static class FrameTriangleRecording
{
    private static ProfilerRecorder recorder;
    private static bool recording;
    private static int lastFrame;
    private static int samples;
    private static long total;
    private static long peak;

    [MenuItem("Phasma/Start or Stop Triangle Recording (Play Mode)")]
    private static void Toggle()
    {
        if (recording)
        {
            Finish();
            return;
        }
        if (!EditorApplication.isPlaying) return;

        recorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        if (!recorder.Valid)
        {
            recorder.Dispose();
            Debug.LogWarning("Unity's Triangles Count counter is unavailable in this session.");
            return;
        }

        recording = true;
        lastFrame = Time.renderedFrameCount;
        samples = 0;
        total = 0;
        peak = 0;
        EditorApplication.update += Sample;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    private static void Sample()
    {
        int frame = Time.renderedFrameCount;
        if (EditorApplication.isPaused || frame == lastFrame || recorder.Count == 0) return;

        lastFrame = frame;
        long triangles = recorder.LastValue;
        total += triangles;
        peak = System.Math.Max(peak, triangles);
        samples++;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode) Finish();
    }

    private static void Finish()
    {
        EditorApplication.update -= Sample;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        recorder.Dispose();
        recording = false;
        if (samples > 0)
            Debug.Log($"Triangles per captured frame: mean {(double)total / samples:N0}, peak {peak:N0}, {samples:N0} samples.");
    }
}
