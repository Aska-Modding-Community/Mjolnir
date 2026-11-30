using UnityEngine;

namespace Mjolnir.ModKit
{
    /// <summary>What group an imported skeleton of the game belongs to, for the kit to lay it out and name it.</summary>
    public enum RigKind
    {
        /// <summary>A body the player plays.</summary>
        Character,
        /// <summary>A villager's body.</summary>
        Villager,
        /// <summary>A beast of the world: critters, deer, wolves, bears, the tame ones.</summary>
        Animal,
        /// <summary>What fights the settlement: the undead and the hostile folk.</summary>
        Enemy,
    }

    /// <summary>
    /// What an imported skeleton of the game is, as the game wrote it: the group it belongs to, the characters or creatures that
    /// stand on it, and the name of the bone its skeleton hangs from (<c>master</c> on the people and most beasts,
    /// <c>RigRoot</c> on the deer and the dogs), which tells the skeleton's bones from the model's parts beside them. Put on
    /// every skeleton prefab by Import Rigs; only the kit's, since those prefabs never go into a bundle.
    /// </summary>
    public sealed class RigInfo : MonoBehaviour
    {
        public RigKind Kind = RigKind.Character;

        /// <summary>The game's characters or creatures on this skeleton, as the game named them.</summary>
        public string[] Covers = new string[0];

        /// <summary>The bone the skeleton hangs from; what is beside it under the root is a model's part.</summary>
        public string SkeletonRoot = "master";
    }
}
