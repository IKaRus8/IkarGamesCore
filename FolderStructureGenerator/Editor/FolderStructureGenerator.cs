using System.IO;
using UnityEditor;

namespace Core.FolderStructureGenerator.Editor
{
    public static class FolderStructureGenerator
    {
        public static void CreateFolders(string parentPath, FolderNode node)
        {
            string currentPath = Path.Combine(parentPath, node.name);
            if (!AssetDatabase.IsValidFolder(currentPath))
            {
                AssetDatabase.CreateFolder(parentPath, node.name);
            }

            foreach (var child in node.children)
            {
                CreateFolders(currentPath, child);
            }
        }
    }
}