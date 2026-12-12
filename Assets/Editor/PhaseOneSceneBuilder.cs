using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using OverPeak.Core;
using OverPeak.Input;
using OverPeak.Player;
using OverPeak.UI;
using OverPeakRecreation.Combat;
using OverPeakRecreation.Character;
using OverPeakRecreation.World;

namespace OverPeak.EditorTools
{
    public static class PhaseOneSceneBuilder
    {
        private const string SceneFolder = "Assets/Scenes";
        private const string ScenePath = SceneFolder + "/Bootstrap.unity";
        [MenuItem("OverPeak/Phase 1/Create Playable Test Scene")]
        public static void CreateScene()
        {
            if (!AssetDatabase.IsValidFolder(SceneFolder)) AssetDatabase.CreateFolder("Assets", "Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("GameBootstrap").AddComponent<GameBootstrap>();
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Test Ground";
            ground.transform.localScale = new Vector3(12f, 1f, 12f);
            CreateObstacle("Obstacle A", new Vector3(3f, 0.75f, 4f), new Vector3(1.5f, 1.5f, 1.5f));
            CreateObstacle("Obstacle B", new Vector3(-4f, 1f, 7f), new Vector3(2f, 2f, 2f));
            var player = new GameObject("Player");
            player.tag = "Player";
            player.AddComponent<HeroHealth>();
            player.transform.position = new Vector3(0f, 1.05f, 0f);
            var controller = player.AddComponent<CharacterController>();
            controller.center = Vector3.zero; controller.height = 2f; controller.radius = 0.35f;
            var input = player.AddComponent<PlayerInputReader>();
            var motor = player.AddComponent<ThirdPersonMotor>();
            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.position = new Vector3(0f, 3f, -4.2f);
            cameraObject.AddComponent<Camera>(); cameraObject.AddComponent<AudioListener>();
            var cameraRig = cameraObject.AddComponent<ThirdPersonCamera>();
            var laserObject = new GameObject("Hero Laser");
            var laser = laserObject.AddComponent<LineRenderer>();
            laser.positionCount = 2; laser.startWidth = 0.08f; laser.endWidth = 0.025f;
            var abilities = player.AddComponent<HeroAbilityController>();
            player.AddComponent<HeroRespawnController>();
            var interaction = player.AddComponent<PlayerInteractionController>();
            SetReference(interaction, "viewCamera", cameraObject.GetComponent<Camera>());
            SetReference(abilities, "aimCamera", cameraObject.GetComponent<Camera>());
            SetReference(abilities, "abilityOrigin", cameraObject.transform);
            SetReference(abilities, "laserLine", laser);
            SetReference(abilities, "animationDriver", null);
            laserObject.transform.SetParent(player.transform, false);
            CreateObstacle("Ability Test Target", new Vector3(0f, 1f, 8f), new Vector3(1f, 2f, 1f)).AddComponent<SimpleDamageable>();
            SetReference(motor, "input", input); SetReference(motor, "cameraTransform", cameraObject.transform);
            SetReference(cameraRig, "target", player.transform); SetReference(cameraRig, "input", input);
            var lightObject = new GameObject("Directional Light");
            var light = lightObject.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.2f;
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            CreatePrototypeEnemy();
            CreateMobileControls(abilities);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            Debug.Log("OverPeak Phase 1 scene created at " + ScenePath);
        }
        private static void CreatePrototypeEnemy()
        {
            var enemy = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            enemy.name = "Prototype Enemy";
            enemy.transform.position = new Vector3(5f, 1f, 8f);
            enemy.AddComponent<OverPeakRecreation.AI.EnemyChaseController>();
            enemy.AddComponent<SimpleDamageable>();
        }

        private static GameObject CreateObstacle(string name, Vector3 position, Vector3 scale)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = name; obj.transform.position = position; obj.transform.localScale = scale;
            return obj;
        }
        private static void CreateMobileControls(HeroAbilityController abilities)
        {
            var eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<EventSystem>(); eventSystem.AddComponent<InputSystemUIInputModule>();
            var canvasObject = new GameObject("Mobile Controls", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f); scaler.matchWidthOrHeight = 0.5f;
            var joystick = Panel(canvasObject.transform, "Move Joystick", new Vector2(0.12f, 0.18f), new Vector2(0.12f, 0.18f), new Vector2(220f, 220f));
            var handle = Panel(joystick.transform, "Handle", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(90f, 90f));
            var joystickLogic = joystick.AddComponent<VirtualJoystick>();
            SetReference(joystickLogic, "background", joystick.GetComponent<RectTransform>()); SetReference(joystickLogic, "handle", handle.GetComponent<RectTransform>());
            var look = Panel(canvasObject.transform, "Look Area", new Vector2(0.56f, 0.08f), new Vector2(0.98f, 0.92f), Vector2.zero);
            look.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.015f); look.AddComponent<TouchLookArea>();
            var jump = Panel(canvasObject.transform, "Jump Button", new Vector2(0.88f, 0.2f), new Vector2(0.88f, 0.2f), new Vector2(150f, 150f));
            jump.AddComponent<JumpButton>();
            var label = new GameObject("Label", typeof(RectTransform), typeof(Text)); label.transform.SetParent(jump.transform, false);
            var text = label.GetComponent<Text>(); text.text = "JUMP"; text.alignment = TextAnchor.MiddleCenter;
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf"); text.color = Color.white;
            var rect = label.GetComponent<RectTransform>(); rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;

            var flight = Panel(canvasObject.transform, "Flight Button", new Vector2(0.88f, 0.42f), new Vector2(0.88f, 0.42f), new Vector2(150f, 110f));
            flight.AddComponent<FlightToggleButton>();
            AddLabel(flight.transform, "FLY");

            var boost = Panel(canvasObject.transform, "Boost Button", new Vector2(0.88f, 0.57f), new Vector2(0.88f, 0.57f), new Vector2(150f, 110f));
            boost.AddComponent<FlightBoostButton>();
            AddLabel(boost.transform, "BOOST");

            CreateAbilityButton(canvasObject.transform, abilities, "PUNCH", HeroAbilityButton.ActionType.ChargePunch, new Vector2(0.72f, 0.2f));
            CreateAbilityButton(canvasObject.transform, abilities, "LASER", HeroAbilityButton.ActionType.ToggleLaser, new Vector2(0.72f, 0.36f));
            CreateAbilityButton(canvasObject.transform, abilities, "GRAB", HeroAbilityButton.ActionType.ToggleTelekinesis, new Vector2(0.72f, 0.52f));
            CreateAbilityButton(canvasObject.transform, abilities, "THROW", HeroAbilityButton.ActionType.ThrowTelekinesis, new Vector2(0.72f, 0.68f));
        }
        private static void CreateAbilityButton(Transform parent, HeroAbilityController abilities, string label, HeroAbilityButton.ActionType action, Vector2 anchor)
        {
            var button = Panel(parent, label + " Button", anchor, anchor, new Vector2(130f, 90f));
            var component = button.AddComponent<HeroAbilityButton>();
            var serialized = new SerializedObject(component);
            serialized.FindProperty("abilities").objectReferenceValue = abilities;
            serialized.FindProperty("action").enumValueIndex = (int)action;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AddLabel(button.transform, label);
        }
        private static void AddLabel(Transform parent, string caption)
        {
            var label = new GameObject("Label", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(parent, false);
            var text = label.GetComponent<Text>();
            text.text = caption; text.alignment = TextAnchor.MiddleCenter;
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf"); text.color = Color.white;
            var rect = label.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
        }
        private static GameObject Panel(Transform parent, string name, Vector2 min, Vector2 max, Vector2 size)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image)); obj.transform.SetParent(parent, false);
            var rect = obj.GetComponent<RectTransform>(); rect.anchorMin = min; rect.anchorMax = max; rect.sizeDelta = size; rect.anchoredPosition = Vector2.zero;
            obj.GetComponent<Image>().color = new Color(0.1f, 0.15f, 0.2f, 0.35f); return obj;
        }
        private static void SetReference(Object target, string propertyName, Object value)
        {
            var serialized = new SerializedObject(target); serialized.FindProperty(propertyName).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
