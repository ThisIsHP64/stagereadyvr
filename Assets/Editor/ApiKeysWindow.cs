#if UNITY_EDITOR
using StageReadyVR.Config;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Saves the AssemblyAI and OpenAI keys once for editor play mode. They go to the
/// same app-private file the headset uses (under the editor's persistentDataPath,
/// outside the project), so they survive restarts and never reach git or a build.
/// On the headset, keys are entered once from the Import Files upload page.
/// </summary>
public sealed class ApiKeysWindow : EditorWindow
{
    string assemblyKey = string.Empty;
    string openAiKey = string.Empty;
    string message = string.Empty;

    [MenuItem("StageReadyVR/API Keys")]
    public static void Open()
    {
        var window = GetWindow<ApiKeysWindow>("API Keys");
        window.minSize = new Vector2(480, 230);
        window.Show();
    }

    void OnGUI()
    {
        LocalSecrets secrets = LocalSecrets.Default;
        EditorGUILayout.LabelField("StageReadyVR api keys", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Saved once to " + secrets.FilePath + ". Leave a field blank to keep the saved key.", MessageType.Info);

        EditorGUILayout.LabelField("AssemblyAI", secrets.Has(LocalSecrets.AssemblyAi) ? "set" : "missing");
        EditorGUILayout.LabelField("OpenAI", secrets.Has(LocalSecrets.OpenAi) ? "set" : "missing");

        assemblyKey = EditorGUILayout.PasswordField("New AssemblyAI key", assemblyKey);
        openAiKey = EditorGUILayout.PasswordField("New OpenAI key", openAiKey);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Save")) Save(secrets);
            if (GUILayout.Button("Clear saved keys")) Clear(secrets);
        }
        if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.None);
    }

    void Save(LocalSecrets secrets)
    {
        message = "Saved.";
        if (!string.IsNullOrWhiteSpace(assemblyKey) && !secrets.Set(LocalSecrets.AssemblyAi, assemblyKey, out string error))
            message = "AssemblyAI: " + error;
        else if (!string.IsNullOrWhiteSpace(openAiKey) && !secrets.Set(LocalSecrets.OpenAi, openAiKey, out error))
            message = "OpenAI: " + error;

        // do not keep a second copy of a key in the window
        assemblyKey = openAiKey = string.Empty;
        GUI.FocusControl(null);
    }

    void Clear(LocalSecrets secrets)
    {
        if (!EditorUtility.DisplayDialog("Clear api keys", "Remove both saved keys from this machine?", "Clear", "Cancel")) return;
        secrets.Set(LocalSecrets.AssemblyAi, string.Empty, out _);
        secrets.Set(LocalSecrets.OpenAi, string.Empty, out _);
        message = "Saved keys cleared.";
    }

    void OnDisable()
    {
        assemblyKey = openAiKey = string.Empty;
    }
}
#endif
