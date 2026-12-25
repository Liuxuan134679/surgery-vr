using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ShuQi.Editor
{
    // 命令行回归入口（仅在独立工程副本中使用）：
    // Unity.exe -batchmode -projectPath <副本> -buildTarget Android -executeMethod ShuQi.Editor.BatchChecks.Procedure -logFile <日志>
    // Procedure 只跑大厅 → S05–S07 引导入场；Full 跑完整回归。结束后按结果退出，0 为通过。
    [InitializeOnLoad]
    public static class BatchChecks
    {
        const string Pending="Temp/BatchChecks.pending";
        const string Marker="Temp/HallRuntimeCheck.active";
        const string Result="Temp/LearningHallChecks/runtime-result.txt";
        static double deadline, exitAt;
        static int pendingExit=-1;

        static BatchChecks()
        {
            if(Application.isBatchMode && File.Exists(Pending)) { deadline=EditorApplication.timeSinceStartup+600; EditorApplication.update+=Poll; }
        }

        public static void Procedure()=>Run("procedure");
        public static void Full()=>Run("1");
        public static void Validate()
        {
            LearningHallSetup.Validate();
            KeepOutputs();
            EditorApplication.Exit(0);
        }

        static void Run(string marker)
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/学习大厅.unity");
            Directory.CreateDirectory("Temp/LearningHallChecks");
            File.WriteAllText(Result,"RUNNING");
            File.WriteAllText(Marker,marker);
            File.WriteAllText(Pending,marker);
            deadline=EditorApplication.timeSinceStartup+600;
            EditorApplication.update-=Poll; EditorApplication.update+=Poll;
            EditorApplication.isPlaying=true;
        }

        static void KeepOutputs()
        {
            const string Keep="Logs/LearningHallChecks";
            if(Directory.Exists(Keep)) Directory.Delete(Keep,true);
            Directory.CreateDirectory(Keep);
            if(Directory.Exists("Temp/LearningHallChecks"))
                foreach(var file in Directory.GetFiles("Temp/LearningHallChecks")) File.Copy(file,Path.Combine(Keep,Path.GetFileName(file)),true);
        }

        static void Poll()
        {
            if(pendingExit>=0)
            {
                if(!EditorApplication.isCompiling && !EditorApplication.isUpdating && EditorApplication.timeSinceStartup>=exitAt)
                {
                    int code=pendingExit; pendingExit=-1;
                    EditorApplication.update-=Poll;
                    EditorApplication.Exit(code);
                }
                return;
            }
            bool timeout=EditorApplication.timeSinceStartup>deadline;
            if(!timeout && (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating || File.Exists(Marker))) return;
            string result=File.Exists(Result)?File.ReadAllText(Result):"MISSING";
            if(timeout) result="FAIL batch timeout\n"+result;
            if(File.Exists(Pending)) File.Delete(Pending);
            if(File.Exists(Marker)) File.Delete(Marker);
            KeepOutputs();
            Debug.Log("BATCH CHECK RESULT\n"+result);
            pendingExit=result.StartsWith("PASS")?0:1;
            exitAt=EditorApplication.timeSinceStartup+1.0;
        }
    }
}
