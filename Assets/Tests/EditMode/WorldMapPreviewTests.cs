using System.IO;
using System.Linq;
using EpochOfWar.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Tests.EditMode
{
    public class WorldMapPreviewTests
    {
        [TestCase("NEW RUN", 114, 38)]
        [TestCase("LOADOUT", 124, 34)]
        public void MapButtonFitsAfterEnglishSwitch(string english, int width, int height)
        {
            var root = new GameObject("Map UI test", typeof(RectTransform));
            root.SetActive(false);
            try
            {
                var map = root.AddComponent<EpochOfWar.WorldMap.WorldMapController>();
                var factory = map.GetType().GetMethod("CreateButton",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var button = (RectTransform)factory.Invoke(map, new object[] {
                    root.transform, "Button", "", Vector2.zero, new Vector2(width, height), Color.white, null });
                var label = button.GetComponentInChildren<UnityEngine.UI.Text>(true);
                label.text = english;
                Assert.AreEqual(HorizontalWrapMode.Wrap, label.horizontalOverflow);
                Assert.AreEqual(VerticalWrapMode.Truncate, label.verticalOverflow);
                var settings = label.GetGenerationSettings(label.rectTransform.rect.size);
                using (var text = new TextGenerator())
                {
                    Assert.IsTrue(text.Populate(english, settings));
                    Assert.AreEqual(english.Length, text.characterCountVisible);
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void PreviewIsTransientAndDoesNotStartTheCampaign()
        {
            var original = SceneManager.GetActiveScene();
            const string path = "Assets/Scenes/WorldMap_Main.unity";
            if (SceneManager.GetSceneByPath(path).isLoaded)
                Assert.Ignore("Run from a different scene to avoid modifying an open map.");
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                WorldMapPreview.Refresh();
                WorldMapPreview.Refresh();
                var preview = Resources.FindObjectsOfTypeAll<SpriteRenderer>()
                    .Single(r => r.name == "World Map (Editor Preview)");
                Assert.IsTrue(preview.sprite);
                Assert.AreEqual(HideFlags.HideAndDontSave, preview.gameObject.hideFlags);
                Assert.IsFalse(scene.isDirty);
                Assert.IsFalse(scene.GetRootGameObjects().Any(o => o.GetComponentInChildren<Canvas>()));
                var output = System.Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("-mapShot="));
                if (output != null) Capture(scene.GetRootGameObjects().Select(o => o.GetComponent<Camera>()).First(c => c), output.Substring(9));
                WorldMapPreview.Clear();
                Assert.IsTrue(preview == null);
                Assert.IsFalse(scene.isDirty);
            }
            finally
            {
                WorldMapPreview.Clear();
                SceneManager.SetActiveScene(original);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        static void Capture(Camera camera, string path)
        {
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(960, 540, 24);
            var texture = new Texture2D(960, 540, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                WorldMapPreview.Refresh();
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Assert.Greater(texture.GetPixels32().Distinct().Take(100).Count(), 50);
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(texture);
            }
        }
    }
}

