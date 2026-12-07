using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;

namespace StageReadyVR.Import.Tests
{
    /// <summary>
    /// The headset build only shows a frame when xr management starts the loader at launch.
    /// With it off the pico stays on its loading circle forever, and nothing in the editor
    /// reveals it, so the android settings are checked here.
    /// Reached by reflection so the test assembly needs no xr management reference.
    /// </summary>
    public class XrStartupSettingsTests
    {
        static object AndroidSettings()
        {
            Type perTarget = Type.GetType("UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget, Unity.XR.Management.Editor");
            Assert.IsNotNull(perTarget, "xr management editor assembly not found");
            MethodInfo forTarget = perTarget.GetMethod("XRGeneralSettingsForBuildTarget", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(forTarget, "XRGeneralSettingsForBuildTarget not found");
            object settings = forTarget.Invoke(null, new object[] { BuildTargetGroup.Android });
            Assert.IsNotNull(settings, "no xr settings exist for android");
            return settings;
        }

        [Test]
        public void AndroidStartsXrOnLaunch()
        {
            object settings = AndroidSettings();
            PropertyInfo init = settings.GetType().GetProperty("InitManagerOnStart");
            Assert.IsNotNull(init, "InitManagerOnStart not found");
            Assert.IsTrue((bool)init.GetValue(settings),
                "Initialize XR on Startup is off for Android, so the headset never leaves its loading screen");
        }

        [Test]
        public void AndroidHasAnXrLoader()
        {
            object settings = AndroidSettings();
            object manager = settings.GetType().GetProperty("Manager")?.GetValue(settings);
            Assert.IsNotNull(manager, "android xr settings have no loader manager");
            var loaders = manager.GetType().GetProperty("activeLoaders")?.GetValue(manager) as ICollection;
            Assert.IsNotNull(loaders, "activeLoaders not found");
            Assert.Greater(loaders.Count, 0, "no xr loader is assigned for android");
        }

        // the next checks keep the headset inside its frame budget; a full auditorium
        // dropped to a few frames a second without them

        static SerializedObject LoadAsset(string path)
        {
            UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(path);
            Assert.IsNotNull(asset, path + " is missing");
            return new SerializedObject(asset);
        }

        [Test]
        public void PicoRendersBothEyesInOnePass()
        {
            SerializedProperty mode = LoadAsset("Assets/XR/Settings/PXR_Settings.asset").FindProperty("stereoRenderingModeAndroid");
            Assert.IsNotNull(mode, "stereoRenderingModeAndroid not found");
            Assert.AreEqual(1, mode.intValue, "android stereo rendering must be multiview, not multi pass");
        }

        [Test]
        public void PicoUsesFoveatedRendering()
        {
            SerializedProperty level = LoadAsset("Assets/Resources/PXR_ProjectSetting.asset").FindProperty("foveationLevel");
            Assert.IsNotNull(level, "foveationLevel not found");
            Assert.GreaterOrEqual(level.intValue, 0, "fixed foveated rendering is off");
        }

        [Test]
        public void AndroidQualitySkinsWithTwoBones()
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            Assert.IsNotEmpty(assets, "quality settings unreadable");
            var quality = new SerializedObject(assets[0]);

            int androidLevel = -1;
            SerializedProperty defaults = quality.FindProperty("m_PerPlatformDefaultQuality");
            for (int i = 0; i < defaults.arraySize; i++)
            {
                SerializedProperty pair = defaults.GetArrayElementAtIndex(i);
                if (pair.FindPropertyRelative("first").stringValue == "Android") androidLevel = pair.FindPropertyRelative("second").intValue;
            }
            Assert.GreaterOrEqual(androidLevel, 0, "no default quality level for android");

            SerializedProperty level = quality.FindProperty("m_QualitySettings").GetArrayElementAtIndex(androidLevel);
            Assert.AreEqual(2, level.FindPropertyRelative("skinWeights").intValue, "android skinning should use two bones per vertex");
        }
    }
}
