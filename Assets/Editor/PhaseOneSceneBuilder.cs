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
            SetReference(motor, "input", input); SetReference(motor, "cameraTransform", cameraObject.transform);
            SetReference(cameraRig, "target", player.transform); SetReference(cameraRig, "input", input);
            var lightObject = new GameObject("Directional Light");
            var light = lightObject.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.2f;
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            CreateMobileControls();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            Debug.Log("OverPeak Phase 1 scene created at " + ScenePath);
        }
        private static void CreateObstacle(string name, Vector3 position, Vector3 scale)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = name; obj.transform.position = position; obj.transform.localScale = scale;
        }
        private static void CreateMobileControls()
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
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.color = Color.white;
            var rect = label.GetComponent<RectTransform>(); rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
            CreateSettings(canvasObject.transform);
        }
        private static void CreateSettings(Transform canvas)
        {
            var settings = Panel(canvas, "Settings Panel", new Vector2(0.3f, 0.3f), new Vector2(0.7f, 0.7f), Vector2.zero);
            settings.SetActive(false);
            var update = Panel(settings.transform, "Check For Update", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(480f, 140f));
            update.AddComponent<UpdateButton>();
            AddLabel(update, "CHECK FOR UPDATE");
            var gear = Panel(canvas, "Settings Button", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(170f, 80f));
            gear.GetComponent<RectTransform>().pivot = new Vector2(1f, 1f);
            gear.GetComponent<RectTransform>().anchoredPosition = new Vector2(-40f, -60f); // clear of the status bar and camera cutout
            var toggle = gear.AddComponent<SettingsToggle>();
            SetReference(toggle, "panel", settings);
            AddLabel(gear, "SETTINGS");
        }
        private static void AddLabel(GameObject parent, string value)
        {
            var label = new GameObject("Label", typeof(RectTransform), typeof(Text)); label.transform.SetParent(parent.transform, false);
            var text = label.GetComponent<Text>(); text.text = value; text.alignment = TextAnchor.MiddleCenter;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.color = Color.white;
            var rect = label.GetComponent<RectTransform>(); rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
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
