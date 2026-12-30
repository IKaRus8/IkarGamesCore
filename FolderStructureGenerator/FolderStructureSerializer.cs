using System.Collections.Generic;
using UnityEngine;

namespace Core.FolderStructureGenerator
{
    public static class FolderStructureSerializer
    {
        public static string Serialize(List<FolderNode> nodes)
        {
            return JsonUtility.ToJson(new FolderNodeWrapper { nodes = nodes }, true);
        }

        public static List<FolderNode> Deserialize(string json)
        {
            return JsonUtility.FromJson<FolderNodeWrapper>(json).nodes;
        }

        [System.Serializable]
        private class FolderNodeWrapper
        {
            public List<FolderNode> nodes = new();
        }
    }
}