using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Core.FolderStructureGenerator.Editor
{
    public class FolderStructureEditorWindow : EditorWindow
    {
        [MenuItem("Tools/Folder Structure Generator")]
        public static void ShowWindow()
        {
            GetWindow<FolderStructureEditorWindow>("Folder Structure Generator");
        }

        private List<FolderNode> rootNodes = new();
        private Vector2 scroll;
        private string rootPath = "Assets";
        private string templateFilePath = string.Empty;

        private const string TemplateFolderPath = "Assets/Settings/FolderStructureTemplates";

        private void OnEnable()
        {
            if (!Directory.Exists(TemplateFolderPath))
            {
                Directory.CreateDirectory(TemplateFolderPath);
            }
        }

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);

            for (int i = 0; i < rootNodes.Count; i++)
            {
                DrawNode(rootNodes[i]);
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.Space();

            // Remove marked root nodes
            rootNodes.RemoveAll(n => n.markedForDeletion);

            EditorGUILayout.LabelField("Root Folder Path:");
            EditorGUILayout.BeginHorizontal();
            rootPath = EditorGUILayout.TextField(rootPath);
            if (GUILayout.Button("Select", GUILayout.Width(60)))
            {
                string selected = EditorUtility.OpenFolderPanel("Select Root Folder", "Assets", "");
                if (!string.IsNullOrEmpty(selected))
                {
                    if (selected.StartsWith(Application.dataPath))
                    {
                        rootPath = "Assets" + selected.Substring(Application.dataPath.Length);
                    }
                    else
                    {
                        Debug.LogWarning("Selected folder must be inside the Assets folder.");
                    }
                }
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Add Root Folder"))
            {
                rootNodes.Add(new FolderNode("New Folder"));
            }

            if (GUILayout.Button("Clear"))
            {
                rootNodes.Clear();
                templateFilePath = string.Empty;
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space();
            if (GUILayout.Button("Generate Folder Structure"))
            {
                foreach (var root in rootNodes)
                {
                    FolderStructureGenerator.CreateFolders(rootPath, root);
                }

                AssetDatabase.Refresh();
                Debug.Log($"Folder structure generated under '{rootPath}'.");
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Template File:");
            EditorGUILayout.BeginHorizontal();
            templateFilePath = EditorGUILayout.TextField(templateFilePath);
            if (GUILayout.Button("Select", GUILayout.Width(60)))
            {
                string selected = EditorUtility.OpenFilePanel("Select Template", TemplateFolderPath, "json");
                if (!string.IsNullOrEmpty(selected))
                {
                    templateFilePath = selected;
                    string json = File.ReadAllText(templateFilePath);
                    rootNodes = FolderStructureSerializer.Deserialize(json);
                    Debug.Log("Template loaded.");
                }
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Save Template As..."))
            {
                string path = EditorUtility.SaveFilePanel("Save Folder Structure Template",
                    TemplateFolderPath,
                    "NewTemplate",
                    "json");
                if (!string.IsNullOrEmpty(path))
                {
                    string json = FolderStructureSerializer.Serialize(rootNodes);
                    File.WriteAllText(path, json);
                    Debug.Log("Template saved.");
                }
            }

            if (GUILayout.Button("Overwrite Template") && !string.IsNullOrEmpty(templateFilePath))
            {
                string json = FolderStructureSerializer.Serialize(rootNodes);
                File.WriteAllText(templateFilePath, json);
                Debug.Log("Template overwritten.");
            }

            EditorGUILayout.EndHorizontal();
        }

        private void DrawNode(FolderNode node, int indent = 0)
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(indent * 20);

            node.isExpanded = EditorGUILayout.Foldout(node.isExpanded, node.name, true);

            if (node.isExpanded)
            {
                node.name = EditorGUILayout.TextField(node.name);

                GUI.backgroundColor = Color.green;
                if (GUILayout.Button("+", GUILayout.Width(20)))
                {
                    node.children.Add(new FolderNode("New Folder"));
                }

                GUI.backgroundColor = Color.red;
                if (GUILayout.Button("-", GUILayout.Width(20)))
                {
                    node.markedForDeletion = true;
                }

                GUI.backgroundColor = Color.white;
            }

            EditorGUILayout.EndHorizontal();

            node.children.RemoveAll(n => n.markedForDeletion);

            if (node.isExpanded)
            {
                for (int i = 0; i < node.children.Count; i++)
                {
                    DrawNode(node.children[i], indent + 1);
                }
            }
        }
    }
}