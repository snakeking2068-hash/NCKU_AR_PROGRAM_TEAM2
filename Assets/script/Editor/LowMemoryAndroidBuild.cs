#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// 放進 Assets/script/Editor。只限制目前 Unity 編輯器程序的 Bee 建置並行數，
/// 不寫入 Windows 的使用者／系統環境變數，也不會放進手機 Player。
/// </summary>
[InitializeOnLoad]
public sealed class LowMemoryAndroidBuild : IPreprocessBuildWithReport
{
    private const string VariableName = "BEE_BUILD_THREADS";
    private const int DefaultWorkerCount = 1;
    private static int workerCount = DefaultWorkerCount;

    static LowMemoryAndroidBuild()
    {
        ApplyLimit();
    }

    public int callbackOrder => -10000;

    public void OnPreprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.Android)
            return;

        ApplyLimit();
        Debug.Log(
            "[LowMemoryAndroidBuild] BEE_BUILD_THREADS=" + workerCount + ". " +
            "Android native compilation is limited to reduce peak memory."
        );
    }

    [MenuItem("Tools/TEAM2/Android 打包/套用低記憶體限制", priority = 200)]
    public static void ApplyFromMenu()
    {
        workerCount = DefaultWorkerCount;
        ApplyLimit();
        Debug.Log("[LowMemoryAndroidBuild] BEE_BUILD_THREADS=" +
            Environment.GetEnvironmentVariable(VariableName));
    }

    /// <summary>Temporarily allow up to two jobs for a measured-memory test build.</summary>
    public static IDisposable UseWorkerCount(int requested)
    {
        int previous = workerCount;
        workerCount = Math.Max(1, Math.Min(2, requested));
        ApplyLimit();
        return new RestoreWorkers(previous);
    }

    private sealed class RestoreWorkers : IDisposable
    {
        private readonly int previous;
        private bool disposed;
        internal RestoreWorkers(int value) { previous = value; }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            workerCount = previous;
            ApplyLimit();
        }
    }

    private static void ApplyLimit()
    {
        Environment.SetEnvironmentVariable(
            VariableName,
            workerCount.ToString(),
            EnvironmentVariableTarget.Process
        );
    }
}
#endif
