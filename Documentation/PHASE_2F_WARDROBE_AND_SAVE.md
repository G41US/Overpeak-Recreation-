# Wardrobe runtime and local save data

## Runtime components

- `CharacterWardrobeUI` builds selectable buttons from a `CharacterCostumeCatalog`.
- `CharacterWardrobeSaveData` stores unlocked costume IDs and the equipped ID using local PlayerPrefs.
- `CharacterCostumeController` performs the actual prefab replacement and validates required sockets.
- The wardrobe UI runs after the default Start execution order so the appearance loader can spawn the base hero first.

## Unity setup

1. Create a `CharacterCostumeCatalog` asset and add the costume definitions.
2. Add `CharacterWardrobeSaveData` and `CharacterCostumeController` to the player or a persistent wardrobe object.
3. Assign the `CharacterAppearanceLoader` to the costume controller.
4. Create a wardrobe Canvas with a layout container and a Button prefab containing a Text child.
5. Add `CharacterWardrobeUI`; assign catalog, controller, save data, container, button prefab and optional selected-costume label.
6. Set the save data's starting costume ID to an ID present in the catalog.

The starting costume is always treated as unlocked. Other costumes remain locked until another game system calls `Unlock(costumeId)`. No shop, premium currency or network dependency is included.

## Save format

PlayerPrefs keys are namespaced by the configurable save key:
- `<key>.equipped`
- `<key>.unlocked`

This is local device storage only. It is not cloud-synced, tamper-proof or suitable for authoritative multiplayer inventory.

## Validation and known limitations

- The editor menu `OverPeak > Characters > Validate Selected Costume` checks basic prefab structure.
- It cannot prove that skinned meshes share the correct skeleton or bind pose.
- Material overrides are positional by renderer material slot; production art should use consistent material slot ordering.
- Costume replacement currently expects modular prefabs to be rig-compatible and correctly aligned to their named socket.
- The wardrobe UI is a functional scaffold, not a finished illustrated menu. Add thumbnails, rarity/description panels, preview rotation, unlock requirements and controller/gamepad navigation after real art is imported.
