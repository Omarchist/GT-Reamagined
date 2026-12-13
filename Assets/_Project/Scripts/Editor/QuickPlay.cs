using UnityEditor;
using UnityEngine;

namespace GTR.EditorTools
{
    /// <summary>
    /// Opens the editor straight into a drivable scene from the command line: builds the scene,
    /// then starts Play mode. For example:
    ///   Unity -projectPath . -executeMethod GTR.EditorTools.QuickPlay.MainMenu
    /// </summary>
    public static class QuickPlay
    {
        /// <summary>Opens the main menu and plays it (building it first if needed).</summary>
        public static void MainMenu()
        {
            if (!System.IO.File.Exists(MainMenuBuilder.ScenePath)) MainMenuBuilder.Build();
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(MainMenuBuilder.ScenePath);
            Play();
        }

        /// <summary>Builds the oval test scene and drives it.</summary>
        public static void TestTrack()
        {
            TestSceneBuilder.Build();
            Play();
        }

        /// <summary>Builds the Copperleaf Hills GP layout and drives it.</summary>
        public static void CopperleafGP()
        {
            Tracks.CopperleafHills.BuildGP();
            Play();
        }

        private static void Play()
        {
            if (Application.isBatchMode) return;
            // Let the editor finish opening the new scene before entering Play mode.
            EditorApplication.delayCall += EditorApplication.EnterPlaymode;
        }
    }
}
