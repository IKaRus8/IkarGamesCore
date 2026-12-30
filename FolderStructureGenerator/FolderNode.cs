using System.Collections.Generic;

namespace Core.FolderStructureGenerator
{
    [System.Serializable]
    public class FolderNode
    {
        public string name;
        public List<FolderNode> children = new();
        public bool markedForDeletion = false;
        public bool isExpanded = true;

        public FolderNode(string name)
        {
            this.name = name;
        }
    }
}