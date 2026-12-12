using System;
using UnityEngine;

namespace OverPeakRecreation.Character
{
    [CreateAssetMenu(fileName = "CharacterCostumeCatalog", menuName = "OverPeak/Character/Costume Catalog")]
    public sealed class CharacterCostumeCatalog : ScriptableObject
    {
        [SerializeField] private CharacterCostumeDefinition[] costumes;
        public CharacterCostumeDefinition[] Costumes => costumes;

        public CharacterCostumeDefinition Find(string id)
        {
            if (costumes == null) return null;
            foreach (var costume in costumes)
                if (costume != null && string.Equals(costume.CostumeId, id, StringComparison.OrdinalIgnoreCase))
                    return costume;
            return null;
        }
    }
}