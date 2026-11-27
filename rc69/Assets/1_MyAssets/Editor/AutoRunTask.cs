using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Chạy 1 lần khi có file "AutoRun.task" ở thư mục project, nội dung = "TênClass.TênHàm" (static, trả về string).
/// Ghi kết quả ra Logs/AutoRun.log. Dùng để chạy tool Editor mà không cần bấm menu; xoá file này khi không cần.
/// </summary>
[InitializeOnLoad]
static class AutoRunTask
{
    const string TaskFile = "AutoRun.task";
    const string LogFile = "Logs/AutoRun.log";

    static AutoRunTask()
    {
        if (File.Exists(TaskFile)) EditorApplication.delayCall += Run;
    }

    static void Run()
    {
        if (!File.Exists(TaskFile)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
        {
            EditorApplication.delayCall += Run;
            return;
        }
        var task = File.ReadAllText(TaskFile).Trim();
        File.Delete(TaskFile);
        var sb = new StringBuilder($"=== {DateTime.Now} [{task}] ===\n");
        try
        {
            int dot = task.LastIndexOf('.');
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType(task.Substring(0, dot))).FirstOrDefault(t => t != null);
            var method = type?.GetMethod(task.Substring(dot + 1),
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (method == null) throw new Exception("Không tìm thấy " + task);
            sb.AppendLine(method.Invoke(null, null)?.ToString());
        }
        catch (Exception e) { sb.AppendLine("!! LỖI: " + (e.InnerException ?? e)); Debug.LogException(e); }
        Directory.CreateDirectory("Logs");
        File.AppendAllText(LogFile, sb + "\n", Encoding.UTF8);
        Debug.Log(sb.ToString());
    }
}
