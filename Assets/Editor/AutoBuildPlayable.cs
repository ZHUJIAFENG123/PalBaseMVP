using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PalBaseMVP.EditorTools
{
    /// <summary>
    /// 一键打包出「双击就能玩」的 Windows 64 位试玩版。
    ///
    /// 命令行用法（一键试玩.bat 就是这么调的）：
    ///   Unity.exe -batchmode -nographics -quit \
    ///     -projectPath "&lt;工程目录&gt;" \
    ///     -buildTarget Win64 \
    ///     -executeMethod PalBaseMVP.EditorTools.AutoBuildPlayable.BuildWindows64 \
    ///     -logFile "Builds/build.log"
    ///
    /// 流程：生成沙盒场景 → 写入 Build Settings → BuildPipeline 打包到 Builds/PalBaseMVP.exe。
    /// 成功 EditorApplication.Exit(0)，失败 EditorApplication.Exit(1)。
    /// </summary>
    public static class AutoBuildPlayable
    {
        const string BuildFolder = "Builds";
        const string ExeName = "PalBaseMVP.exe";

        /// <summary>编辑器菜单入口：打完不退出编辑器，方便手动使用。</summary>
        [MenuItem("Tools/PalBaseMVP/打包 Windows 试玩版 (Build Windows64)", false, 20)]
        public static void BuildWindows64Menu()
        {
            RunBuild(exitWhenDone: false);
        }

        /// <summary>命令行入口：给 -executeMethod 用。</summary>
        public static void BuildWindows64()
        {
            RunBuild(exitWhenDone: true);
        }

        static void RunBuild(bool exitWhenDone)
        {
            int exitCode = 1;
            try
            {
                exitCode = Run() ? 0 : 1;
            }
            catch (Exception e)
            {
                Debug.LogError("[AutoBuild] 打包抛异常：" + e);
                exitCode = 1;
            }

            if (exitWhenDone)
            {
                Debug.Log("[AutoBuild] 结束，退出码 = " + exitCode);
                EditorApplication.Exit(exitCode);
            }
            else if (exitCode == 0)
            {
                Debug.Log("[AutoBuild] 打包成功：" + ExePath);
            }
            else
            {
                Debug.LogError("[AutoBuild] 打包失败，看上面的报错。");
            }
        }

        static string ExePath
        {
            get { return BuildFolder + "/" + ExeName; }
        }

        static bool Run()
        {
            var scenePath = MvpSceneGenerator.SandboxScenePath;

            // ---------- 1. 场景 ----------
            Debug.Log("[AutoBuild] 1/4 生成沙盒场景：" + scenePath);
            MvpSceneGenerator.GenerateSandboxSceneBatch();

            if (!File.Exists(scenePath))
            {
                Debug.LogError("[AutoBuild] 场景没生成出来，找不到 " + scenePath);
                return false;
            }

            // ---------- 2. Build Settings ----------
            Debug.Log("[AutoBuild] 2/4 把场景写进 Build Settings");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(scenePath, true) };

            // ---------- 3. 构建目标 ----------
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
            {
                if (Application.isBatchMode)
                {
                    // batchmode 里切平台会触发重编译、打断当前执行；
                    // 命令行已带 -buildTarget Win64，这里只是兜底提示。
                    Debug.LogWarning("[AutoBuild] 当前构建目标不是 Windows64（" +
                                     EditorUserBuildSettings.activeBuildTarget +
                                     "），仍然尝试直接打包；失败的话请在 .bat 里保留 -buildTarget Win64。");
                }
                else
                {
                    Debug.Log("[AutoBuild] 3/4 切换构建目标到 StandaloneWindows64");
                    if (!EditorUserBuildSettings.SwitchActiveBuildTarget(
                            BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
                    {
                        Debug.LogError("[AutoBuild] 切换失败：可能没装 Windows Build Support 模块。" +
                                       "Unity Hub → 该版本 → 添加模块 → Windows Build Support (IL2CPP/Mono)。");
                        return false;
                    }
                }
            }
            else
            {
                Debug.Log("[AutoBuild] 3/4 构建目标已是 StandaloneWindows64");
            }

            // ---------- 4. 打包 ----------
            if (!Directory.Exists(BuildFolder)) Directory.CreateDirectory(BuildFolder);
            // 上一次的产物先删掉，避免「打包其实失败但 exe 还在」的假成功。
            if (File.Exists(ExePath)) File.Delete(ExePath);

            Debug.Log("[AutoBuild] 4/4 开始打包 → " + ExePath);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { scenePath },
                locationPathName = ExePath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            Debug.Log("[AutoBuild] 结果 = " + summary.result +
                      "，大小 = " + (summary.totalSize / (1024 * 1024)) + " MB" +
                      "，耗时 = " + summary.totalTime +
                      "，错误数 = " + summary.totalErrors +
                      "，警告数 = " + summary.totalWarnings);

            if (summary.result != BuildResult.Succeeded)
            {
                Debug.LogError("[AutoBuild] 打包失败：" + summary.result + "。详见 Builds/build.log。");
                return false;
            }

            if (!File.Exists(ExePath))
            {
                Debug.LogError("[AutoBuild] 报告说成功，但找不到 " + ExePath);
                return false;
            }

            Debug.Log("[AutoBuild] 打包完成：" + Path.GetFullPath(ExePath));
            return true;
        }
    }
}
