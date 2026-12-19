using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FocusBubble.EditorTools
{
    /// <summary>
    /// "Focus Bubble" menu: one-click setup of the soundtrack system (onboarding carousel, side menu,
    /// pointer input) and the import settings its art and audio need.
    /// </summary>
    public static class SoundtrackCarouselSetup
    {
        const string Root = "Assets/FocusBubble/";

        static readonly (string name, string card, string clip)[] Options =
        {
            ("No soundtrack", "Art/Cards/card_0_none.png",  null),
            ("Alpha waves",   "Art/Cards/card_1_alpha.png", "Audio/alpha_binaural.ogg"),
            ("Beta waves",    "Art/Cards/card_2_beta.png",  "Audio/beta_binaural.ogg"),
            ("Gamma waves",   "Art/Cards/card_3_gamma.png", "Audio/gamma_binaural.ogg"),
        };

        // Centre-pivot sprites (100 px per unit)
        static readonly string[] CenteredArt = { "Art/title_banner.png", "Art/selection_ring.png", "Art/start_button.png" };
        // Figma exports at 2x with a top-left pivot, so 1 unit = 1 Figma pixel
        static readonly string[] MenuArt =
        {
            "btn_closed", "btn_open", "tab_audio", "tab_panels", "tab_companion", "tab_online",
            "arrow_left", "arrow_right", "slider_base", "slider_knob",
        };
        // Desk companions: card art in Art/Companions, plushy models from the ithappy Claw Machine pack
        const string Plush = "Assets/ithappy/Claw_Machine_Free/";
        static readonly string[] Animals = { "Bear", "Cat", "Dog", "Elephant", "Fox", "Koala", "Panda", "Penguin", "Rabbit", "Unicorn" };
        static string CompanionCard(int i) => i == 0 ? "Art/Companions/companion_00_none.png"
            : $"Art/Companions/companion_{i:00}_{Animals[i - 1].ToLowerInvariant()}.png";

        const string Outline = "Art/highlight_outline.png";
        const string MaskSquare = "Art/mask_square.png";

        [MenuItem("Focus Bubble/Set Up Soundtrack UI (rebuild)")]
        static void Create()
        {
            FixImportSettings();

            var old = Object.FindFirstObjectByType<SoundtrackManager>(FindObjectsInactive.Include);
            if (old != null)
            {
                if (!EditorUtility.DisplayDialog("Focus Bubble",
                        "This replaces the existing Soundtrack System in the scene with the new onboarding and side menu. Continue?",
                        "Replace", "Cancel")) return;
                Undo.DestroyObjectImmediate(old.gameObject);
            }

            var root = new GameObject("Soundtrack System");
            Undo.RegisterCreatedObjectUndo(root, "Set Up Soundtrack UI");
            var manager = root.AddComponent<SoundtrackManager>();
            root.GetComponent<AudioSource>().playOnAwake = false;
            manager.options = new SoundtrackOption[Options.Length];
            for (int i = 0; i < Options.Length; i++)
            {
                manager.options[i] = new SoundtrackOption
                {
                    displayName = Options[i].name,
                    card = Load<Sprite>(Options[i].card),
                    clip = Options[i].clip == null ? null : Load<AudioClip>(Options[i].clip),
                };
            }

            var input = root.AddComponent<XRPointerInput>();
            input.outlineSprite = Load<Sprite>(Outline);

            var ob = new GameObject("Onboarding");
            ob.transform.SetParent(root.transform, false);
            var onboarding = ob.AddComponent<SoundtrackCarousel>();
            onboarding.manager = manager;
            onboarding.titleBanner = Load<Sprite>("Art/title_banner.png");
            onboarding.startButton = Load<Sprite>("Art/start_button.png");
            onboarding.sliderBase = Menu("slider_base");
            onboarding.sliderKnob = Menu("slider_knob");
            input.onboarding = onboarding;

            var mo = new GameObject("Focus Menu");
            mo.transform.SetParent(root.transform, false);
            var menu = mo.AddComponent<FocusMenu>();
            menu.manager = manager;
            menu.onboarding = onboarding;
            menu.buttonClosed = Menu("btn_closed");
            menu.buttonOpen = Menu("btn_open");
            menu.tabAudio = Menu("tab_audio");
            menu.tabPanels = Menu("tab_panels");
            menu.tabCompanion = Menu("tab_companion");
            menu.tabOnline = Menu("tab_online");
            menu.arrowLeft = Menu("arrow_left");
            menu.arrowRight = Menu("arrow_right");
            menu.sliderBase = Menu("slider_base");
            menu.sliderKnob = Menu("slider_knob");
            menu.playingRing = Load<Sprite>("Art/selection_ring.png");
            menu.maskSprite = Load<Sprite>(MaskSquare);

            menu.companions = BuildCompanions(root.transform, onboarding);
            BuildBoundary(root.transform, onboarding, menu.companions);

            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject = root;
            Debug.Log("[Focus Bubble] Soundtrack UI set up. Save the scene (Ctrl+S), then press Play.");
        }

        /// <summary>Adds (or rebuilds) the desk companion system under the Soundtrack System.</summary>
        static CompanionManager BuildCompanions(Transform root, SoundtrackCarousel onboarding)
        {
            FixPlushMaterials();
            var old = root.GetComponentInChildren<CompanionManager>(true);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

            var go = new GameObject("Desk Companion");
            Undo.RegisterCreatedObjectUndo(go, "Set Up Desk Companions");
            go.transform.SetParent(root, false);
            var cm = go.AddComponent<CompanionManager>();
            cm.onboarding = onboarding;
            cm.toyMaterial = AssetDatabase.LoadAssetAtPath<Material>(Plush + "Materials/Color_Toys.mat");
            cm.glossyMaterial = AssetDatabase.LoadAssetAtPath<Material>(Plush + "Materials/Color_Glossy.mat");
            cm.options = new CompanionOption[Animals.Length + 1];
            cm.options[0] = new CompanionOption { displayName = "No companion", card = Load<Sprite>(CompanionCard(0)) };
            for (int i = 1; i <= Animals.Length; i++)
            {
                string a = Animals[i - 1];
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Plush + $"Prefabs/Toys/{a}_01.prefab")
                             ?? AssetDatabase.LoadAssetAtPath<GameObject>(Plush + $"Meshes/Toys/{a}_01.fbx");
                if (prefab == null) Debug.LogWarning($"[Focus Bubble] Plushy not found: {a}_01");
                cm.options[i] = new CompanionOption { displayName = a, card = Load<Sprite>(CompanionCard(i)), prefab = prefab };
            }
            return cm;
        }

        /// <summary>Adds (or rebuilds) the desk boundary ring and focus panel under the Soundtrack System.</summary>
        static DeskBoundary BuildBoundary(Transform root, SoundtrackCarousel onboarding, CompanionManager companions)
        {
            var old = root.GetComponentInChildren<DeskBoundary>(true);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var go = new GameObject("Desk Boundary");
            Undo.RegisterCreatedObjectUndo(go, "Set Up Desk Boundary");
            go.transform.SetParent(root, false);
            var b = go.AddComponent<DeskBoundary>();
            b.onboarding = onboarding;
            b.companions = companions;
            return b;
        }

        [MenuItem("Focus Bubble/Add Desk Boundary (focus panel) to Existing Setup")]
        static void AddBoundary()
        {
            var manager = Object.FindFirstObjectByType<SoundtrackManager>(FindObjectsInactive.Include);
            if (manager == null)
            {
                EditorUtility.DisplayDialog("Focus Bubble", "No Soundtrack System in the scene. Use \"Set Up Soundtrack UI (rebuild)\" instead.", "OK");
                return;
            }
            var b = BuildBoundary(manager.transform, manager.GetComponentInChildren<SoundtrackCarousel>(true),
                                  manager.GetComponentInChildren<CompanionManager>(true));
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            Selection.activeGameObject = b.gameObject;
            Debug.Log("[Focus Bubble] Desk boundary added. Save the scene (Ctrl+S), then press Play.");
        }

        [MenuItem("Focus Bubble/Add Desk Companions to Existing Menu")]
        static void AddCompanions()
        {
            FixImportSettings();
            var manager = Object.FindFirstObjectByType<SoundtrackManager>(FindObjectsInactive.Include);
            if (manager == null)
            {
                EditorUtility.DisplayDialog("Focus Bubble", "No Soundtrack System in the scene. Use \"Set Up Soundtrack UI (rebuild)\" instead.", "OK");
                return;
            }
            var onboarding = manager.GetComponentInChildren<SoundtrackCarousel>(true);
            var cm = BuildCompanions(manager.transform, onboarding);
            var menu = manager.GetComponentInChildren<FocusMenu>(true);
            if (menu != null) { Undo.RecordObject(menu, "Set Up Desk Companions"); menu.companions = cm; }
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            Selection.activeGameObject = cm.gameObject;
            Debug.Log("[Focus Bubble] Desk companions added. Save the scene (Ctrl+S), then press Play.");
        }

        /// <summary>
        /// The plushy FBXs use embedded materials that don't render in URP (pink). Point them at the
        /// pack's URP materials, which have the same names (Color_Toys for the body, Color_Glossy for eyes / nose).
        /// </summary>
        [MenuItem("Focus Bubble/Fix Plushy Materials (pink models)")]
        static void FixPlushMaterials()
        {
            var materials = new Dictionary<string, Material>();
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { Plush + "Materials" }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m != null && !materials.ContainsKey(m.name)) materials.Add(m.name, m);
            }
            if (materials.Count == 0) { Debug.LogWarning("[Focus Bubble] No materials found in " + Plush + "Materials"); return; }

            int fixedCount = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { Plush + "Meshes" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is ModelImporter mi)) continue;
                // "Use External Materials (Legacy)" hides the embedded materials, so there is nothing to remap.
                if (mi.materialLocation != ModelImporterMaterialLocation.InPrefab)
                {
                    mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                    mi.SaveAndReimport();
                }
                bool changed = false;
                foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (!(sub is Material embedded)) continue;
                    if (!materials.TryGetValue(embedded.name, out Material target)) continue;
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), embedded.name);
                    mi.AddRemap(id, target);
                    changed = true;
                }
                if (changed) { mi.SaveAndReimport(); fixedCount++; }
            }
            Debug.Log($"[Focus Bubble] Plushy materials: remapped {fixedCount} models to the URP materials.");
        }

        static Sprite Menu(string name) => Load<Sprite>("Art/Menu/" + name + ".png");

        static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(Root + path);
            if (asset == null) Debug.LogWarning($"[Focus Bubble] Not found: {Root + path}");
            return asset;
        }

        [MenuItem("Focus Bubble/Fix Card and Audio Import Settings")]
        static void FixImportSettings()
        {
            foreach (var o in Options) SetSprite(Root + o.card, SpriteAlignment.Center, 100f, Vector4.zero);
            for (int i = 0; i <= Animals.Length; i++) SetSprite(Root + CompanionCard(i), SpriteAlignment.Center, 100f, Vector4.zero);
            foreach (string p in CenteredArt) SetSprite(Root + p, SpriteAlignment.Center, 100f, Vector4.zero);
            foreach (string m in MenuArt) SetSprite(Root + "Art/Menu/" + m + ".png", SpriteAlignment.TopLeft, 2f, Vector4.zero);
            SetSprite(Root + Outline, SpriteAlignment.Center, 100f, new Vector4(36, 36, 36, 36));
            SetSprite(Root + MaskSquare, SpriteAlignment.TopLeft, 4f, Vector4.zero, mipmaps: false);

            foreach (var o in Options)
            {
                if (o.clip == null) continue;
                if (AssetImporter.GetAtPath(Root + o.clip) is AudioImporter ai)
                {
                    ai.forceToMono = false;        // mono would erase the binaural effect
                    ai.loadInBackground = true;
                    AudioImporterSampleSettings s = ai.defaultSampleSettings;
                    s.loadType = AudioClipLoadType.Streaming;   // long tracks stay out of memory
                    s.compressionFormat = AudioCompressionFormat.Vorbis;
                    s.quality = 0.7f;
                    ai.defaultSampleSettings = s;
                    ai.SaveAndReimport();
                }
            }
        }

        static void SetSprite(string path, SpriteAlignment alignment, float pixelsPerUnit, Vector4 border, bool mipmaps = true)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti))
            {
                Debug.LogWarning($"[Focus Bubble] Not found: {path}");
                return;
            }
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = mipmaps;   // reduces shimmer when seen at an angle in VR
            ti.maxTextureSize = 2048;
            var settings = new TextureImporterSettings();
            ti.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)alignment;
            settings.spritePixelsPerUnit = pixelsPerUnit;
            settings.spriteBorder = border;
            settings.spriteMeshType = SpriteMeshType.FullRect;   // needed for the 9-sliced highlight
            ti.SetTextureSettings(settings);
            ti.SaveAndReimport();
        }

        [MenuItem("Focus Bubble/Forget Saved Choices (soundtrack, volume, onboarding, companion)")]
        static void ResetChoice()
        {
            PlayerPrefs.DeleteKey(SoundtrackManager.PrefKey);
            PlayerPrefs.DeleteKey(SoundtrackManager.VolumePrefKey);
            PlayerPrefs.DeleteKey(SoundtrackCarousel.OnboardingDoneKey);
            PlayerPrefs.DeleteKey(CompanionManager.PrefKey);
            PlayerPrefs.Save();
            Debug.Log("[Focus Bubble] Saved soundtrack, volume, onboarding and companion choices cleared.");
        }
    }
}
