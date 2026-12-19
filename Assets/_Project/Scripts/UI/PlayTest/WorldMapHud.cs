using System.Collections.Generic;
using Sweep.Combat;
using Sweep.Core;
using Sweep.Player;
using Sweep.WorldGen;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Sweep.UI.PlayTest
{
    /// <summary>
    /// Full-screen island map (Rust style) on the Map key: painted from the world data, with a lettered
    /// grid, landmark names, the player's position and heading, mouse-wheel zoom and drag to pan.
    /// The player can keep walking while it is open.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    [RequireComponent(typeof(UIDocument))]
    public sealed class WorldMapHud : MonoBehaviour
    {
        private const int GridCells = 20;
        private const float MaxZoom = 8f;

        public static bool IsOpen { get; private set; }
        public static WorldMapHud Instance { get; private set; }

        private UIDocument document;
        private VisualElement host;
        private VisualElement overlay;
        private VisualElement frame;
        private VisualElement viewport;
        private VisualElement content;
        private VisualElement image;
        private VisualElement labels;
        private VisualElement marker;
        private Label loading;
        private Label gridLabel;
        private Label hintLabel;

        private WorldData shownData;
        private float frameSize = 800f;
        private float zoom = 1f;
        private Vector2 pan;
        private bool dragging;
        private int dragPointer = -1;
        private Vector2 dragLast;

        private void Awake()
        {
            Instance = this;
            document = GetComponent<UIDocument>();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                IsOpen = false;
            }
        }

        private void OnDisable()
        {
            IsOpen = false;
            if (overlay != null)
            {
                overlay.style.display = DisplayStyle.None;
            }
        }

        private void Update()
        {
            SweepWorld world = SweepWorld.Instance;
            WorldData data = world != null && world.Ready ? world.Data : null;
            if (data != null)
            {
                // Paint the map in the background as soon as the island exists.
                WorldMapImage.Prepare(data);
            }

            EnsureBuilt();
            if (overlay == null)
            {
                return;
            }

            PlayerController player = PlayerController.Local;
            PlayerHealth health = player != null ? player.GetComponent<PlayerHealth>() : null;
            bool alive = player != null && health != null && !health.IsDead;
            if (!alive || data == null)
            {
                if (IsOpen)
                {
                    Close();
                }

                return;
            }

            HandleKeys();
            if (IsOpen)
            {
                Refresh(data, player);
            }
        }

        private void HandleKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || DevConsole.IsOpen || PlayTestHud.IsPaused)
            {
                return;
            }

            if (!keyboard[Keybinds.Get("Map", Key.M)].wasPressedThisFrame)
            {
                return;
            }

            if (IsOpen)
            {
                Close();
                return;
            }

            if (SurvivalHud.IsOpen && SurvivalHud.Instance != null)
            {
                SurvivalHud.Instance.Close();
            }

            Open();
        }

        public void Open()
        {
            EnsureBuilt();
            if (overlay == null || IsOpen)
            {
                return;
            }

            IsOpen = true;
            overlay.style.display = DisplayStyle.Flex;
            hintLabel.text = Loc.F("Scrollen: zoomen  ·  Slepen: verschuiven  ·  {0} / Esc: sluiten", Keybinds.Label("Map", Key.M));
            SweepSounds.Play(SweepSounds.UiOpen);
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            if (zoom > 1.01f)
            {
                CenterOnPlayer();
            }
        }

        public void Close()
        {
            if (!IsOpen)
            {
                return;
            }

            IsOpen = false;
            dragging = false;
            if (overlay != null)
            {
                overlay.style.display = DisplayStyle.None;
            }

            SweepSounds.Play(SweepSounds.UiClose);
            if (!SurvivalHud.IsOpen && !PlayTestHud.IsPaused)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                UnityEngine.Cursor.visible = false;
            }
        }

        // ------------------------------------------------------------------ building

        private void EnsureBuilt()
        {
            VisualElement rootElement = document != null ? document.rootVisualElement : null;
            if (rootElement == null)
            {
                return;
            }

            VisualElement target = rootElement.Q<VisualElement>("root") ?? rootElement;
            if (overlay != null && overlay.panel != null && host == target)
            {
                return;
            }

            host = target;
            shownData = null;
            overlay = new VisualElement { name = "world-map" };
            overlay.style.position = Position.Absolute;
            overlay.style.left = 0;
            overlay.style.top = 0;
            overlay.style.right = 0;
            overlay.style.bottom = 0;
            // Fully opaque: UI Toolkit alpha reads much lighter in game than its value suggests.
            overlay.style.backgroundColor = new Color(0.035f, 0.04f, 0.045f, 1f);
            overlay.style.alignItems = Align.Center;
            overlay.style.justifyContent = Justify.Center;
            overlay.style.display = IsOpen ? DisplayStyle.Flex : DisplayStyle.None;
            host.Add(overlay);

            frame = new VisualElement();
            frame.style.borderTopWidth = frame.style.borderBottomWidth = frame.style.borderLeftWidth = frame.style.borderRightWidth = 1;
            Color border = new Color(1f, 1f, 1f, 0.18f);
            frame.style.borderTopColor = frame.style.borderBottomColor = frame.style.borderLeftColor = frame.style.borderRightColor = border;
            frame.style.backgroundColor = new Color(0.12f, 0.23f, 0.3f);
            overlay.Add(frame);
            overlay.RegisterCallback<GeometryChangedEvent>(_ => Layout());

            viewport = new VisualElement();
            viewport.style.position = Position.Absolute;
            viewport.style.left = 0;
            viewport.style.top = 0;
            viewport.style.right = 0;
            viewport.style.bottom = 0;
            viewport.style.overflow = Overflow.Hidden;
            frame.Add(viewport);

            content = new VisualElement { pickingMode = PickingMode.Ignore };
            content.style.position = Position.Absolute;
            viewport.Add(content);

            image = Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            content.Add(image);

            VisualElement grid = Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            grid.generateVisualContent += DrawGrid;
            content.Add(grid);

            labels = Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            content.Add(labels);
            for (int row = 0; row < GridCells; row++)
            {
                for (int column = 0; column < GridCells; column++)
                {
                    Label cell = new Label(Column(column) + row) { pickingMode = PickingMode.Ignore };
                    cell.style.position = Position.Absolute;
                    cell.style.left = Length.Percent(column * 100f / GridCells);
                    cell.style.top = Length.Percent(row * 100f / GridCells);
                    cell.style.fontSize = 10;
                    cell.style.color = new Color(0.02f, 0.03f, 0.02f, 0.8f);
                    cell.style.unityFontStyleAndWeight = FontStyle.Bold;
                    cell.style.paddingLeft = 2;
                    cell.style.paddingTop = 1;
                    cell.style.marginLeft = cell.style.marginTop = 0;
                    labels.Add(cell);
                }
            }

            marker = new VisualElement { pickingMode = PickingMode.Ignore };
            marker.style.position = Position.Absolute;
            marker.style.width = 18;
            marker.style.height = 18;
            marker.style.translate = new Translate(Length.Percent(-50), Length.Percent(-50));
            marker.generateVisualContent += DrawMarker;
            content.Add(marker);

            loading = new Label(Loc.T("Eiland in kaart brengen...")) { pickingMode = PickingMode.Ignore };
            loading.style.position = Position.Absolute;
            loading.style.left = 0;
            loading.style.right = 0;
            loading.style.top = Length.Percent(48);
            loading.style.unityTextAlign = TextAnchor.MiddleCenter;
            loading.style.color = new Color(1f, 1f, 1f, 0.7f);
            loading.style.fontSize = 16;
            frame.Add(loading);

            VisualElement header = new VisualElement { pickingMode = PickingMode.Ignore };
            header.style.position = Position.Absolute;
            header.style.left = 28;
            header.style.top = 22;
            overlay.Add(header);
            Label title = new Label(Loc.T("KAART")) { pickingMode = PickingMode.Ignore };
            title.style.fontSize = 26;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = new Color(0.93f, 0.9f, 0.84f);
            title.style.letterSpacing = 3;
            header.Add(title);
            gridLabel = new Label { pickingMode = PickingMode.Ignore };
            gridLabel.style.fontSize = 15;
            gridLabel.style.color = new Color(0.93f, 0.62f, 0.27f);
            header.Add(gridLabel);

            hintLabel = new Label { pickingMode = PickingMode.Ignore };
            hintLabel.style.position = Position.Absolute;
            hintLabel.style.bottom = 18;
            hintLabel.style.left = 0;
            hintLabel.style.right = 0;
            hintLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            hintLabel.style.fontSize = 12;
            hintLabel.style.color = new Color(1f, 1f, 1f, 0.5f);
            overlay.Add(hintLabel);

            viewport.RegisterCallback<WheelEvent>(OnWheel);
            viewport.RegisterCallback<PointerDownEvent>(OnPointerDown);
            viewport.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            viewport.RegisterCallback<PointerUpEvent>(OnPointerUp);
            viewport.RegisterCallback<PointerCaptureOutEvent>(_ => dragging = false);
        }

        private static VisualElement Fill(VisualElement element)
        {
            element.style.position = Position.Absolute;
            element.style.left = 0;
            element.style.top = 0;
            element.style.right = 0;
            element.style.bottom = 0;
            return element;
        }

        private void Layout()
        {
            Rect area = overlay.contentRect;
            if (area.width < 10f || area.height < 10f)
            {
                return;
            }

            frameSize = Mathf.Floor(Mathf.Min(area.width - 80f, area.height - 110f));
            frameSize = Mathf.Max(200f, frameSize);
            frame.style.width = frameSize;
            frame.style.height = frameSize;
            ApplyView();
        }

        private void BuildLandmarks(WorldData data)
        {
            for (int i = labels.childCount - 1; i >= GridCells * GridCells; i--)
            {
                labels.RemoveAt(i);
            }

            if (data.Landmarks == null)
            {
                return;
            }

            foreach (WorldLandmark landmark in data.Landmarks)
            {
                Vector2 uv = ToMap(data, landmark.Position);
                Label label = new Label(landmark.Kind == WorldLandmarkKind.Region ? landmark.Name.ToUpperInvariant() : landmark.Name) { pickingMode = PickingMode.Ignore };
                label.style.position = Position.Absolute;
                label.style.left = Length.Percent(uv.x * 100f);
                label.style.top = Length.Percent(uv.y * 100f);
                label.style.translate = new Translate(Length.Percent(-50), Length.Percent(-50));
                label.style.textShadow = new TextShadow { offset = new Vector2(1f, 1f), blurRadius = 3f, color = new Color(0f, 0f, 0f, 0.85f) };
                label.style.whiteSpace = WhiteSpace.NoWrap;
                switch (landmark.Kind)
                {
                    case WorldLandmarkKind.Region:
                        // Region names sit on snow: dark lettering with a light halo.
                        label.style.fontSize = 20;
                        label.style.letterSpacing = 6;
                        label.style.color = new Color(0.12f, 0.16f, 0.2f, 0.8f);
                        label.style.textShadow = new TextShadow { offset = Vector2.zero, blurRadius = 4f, color = new Color(1f, 1f, 1f, 0.9f) };
                        label.style.unityFontStyleAndWeight = FontStyle.Bold;
                        break;
                    case WorldLandmarkKind.Peak:
                        label.style.fontSize = 12;
                        label.style.paddingLeft = 13;
                        VisualElement peak = new VisualElement { pickingMode = PickingMode.Ignore };
                        peak.style.position = Position.Absolute;
                        peak.style.left = 0;
                        peak.style.top = Length.Percent(50);
                        peak.style.width = 10;
                        peak.style.height = 8;
                        peak.style.translate = new Translate(0, Length.Percent(-50));
                        peak.generateVisualContent += DrawPeak;
                        label.Add(peak);
                        label.style.color = new Color(0.96f, 0.94f, 0.88f);
                        label.style.unityFontStyleAndWeight = FontStyle.Bold;
                        break;
                    case WorldLandmarkKind.Place:
                        // POI: wit, vet, met een klein vierkantje ervoor.
                        label.style.fontSize = 12;
                        label.style.paddingLeft = 11;
                        VisualElement dot = new VisualElement { pickingMode = PickingMode.Ignore };
                        dot.style.position = Position.Absolute;
                        dot.style.left = 0;
                        dot.style.top = Length.Percent(50);
                        dot.style.width = 7;
                        dot.style.height = 7;
                        dot.style.translate = new Translate(0, Length.Percent(-50));
                        dot.style.backgroundColor = new Color(0.95f, 0.55f, 0.25f);
                        dot.style.borderTopWidth = dot.style.borderBottomWidth = dot.style.borderLeftWidth = dot.style.borderRightWidth = 1;
                        dot.style.borderTopColor = dot.style.borderBottomColor = dot.style.borderLeftColor = dot.style.borderRightColor = new Color(0f, 0f, 0f, 0.7f);
                        label.Add(dot);
                        label.style.color = new Color(1f, 0.97f, 0.9f);
                        label.style.unityFontStyleAndWeight = FontStyle.Bold;
                        break;
                    default:
                        label.style.fontSize = 12;
                        label.style.color = new Color(0.78f, 0.9f, 1f);
                        label.style.unityFontStyleAndWeight = FontStyle.Italic;
                        break;
                }

                labels.Add(label);
            }
        }

        // ------------------------------------------------------------------ per frame

        private void Refresh(WorldData data, PlayerController player)
        {
            if (shownData != data)
            {
                Texture2D texture = WorldMapImage.TryGet(data);
                if (texture != null)
                {
                    shownData = data;
                    image.style.backgroundImage = new StyleBackground(texture);
                    BuildLandmarks(data);
                    loading.style.display = DisplayStyle.None;
                }
                else
                {
                    loading.style.display = DisplayStyle.Flex;
                }
            }

            Vector3 position = player.transform.position;
            Vector2 uv = ToMap(data, position);
            marker.style.left = Length.Percent(uv.x * 100f);
            marker.style.top = Length.Percent(uv.y * 100f);
            marker.style.rotate = new Rotate(player.Look.Yaw);

            int column = Mathf.Clamp(Mathf.FloorToInt(uv.x * GridCells), 0, GridCells - 1);
            int row = Mathf.Clamp(Mathf.FloorToInt(uv.y * GridCells), 0, GridCells - 1);
            gridLabel.text = Loc.F("Raster {0}", Column(column) + row) + "   ·   " + WorldClock.Format(WorldClock.Hour);
        }

        private static Vector2 ToMap(WorldData data, Vector3 position)
        {
            float half = data.Size * 0.5f;
            return new Vector2((position.x + half) / data.Size, (half - position.z) / data.Size);
        }

        private static string Column(int index)
        {
            string name = "";
            index++;
            while (index > 0)
            {
                index--;
                name = (char)('A' + index % 26) + name;
                index /= 26;
            }

            return name;
        }

        // ------------------------------------------------------------------ zoom and pan

        private void OnWheel(WheelEvent evt)
        {
            float factor = evt.delta.y > 0f ? 1f / 1.25f : 1.25f;
            ZoomAt(evt.localMousePosition, Mathf.Clamp(zoom * factor, 1f, MaxZoom));
            evt.StopPropagation();
        }

        private void ZoomAt(Vector2 point, float newZoom)
        {
            if (Mathf.Approximately(newZoom, zoom))
            {
                return;
            }

            pan = point - (point - pan) * (newZoom / zoom);
            zoom = newZoom;
            ApplyView();
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0)
            {
                return;
            }

            dragging = true;
            dragPointer = evt.pointerId;
            dragLast = evt.position;
            viewport.CapturePointer(evt.pointerId);
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (!dragging || evt.pointerId != dragPointer)
            {
                return;
            }

            Vector2 position = evt.position;
            pan += position - dragLast;
            dragLast = position;
            ApplyView();
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (evt.pointerId != dragPointer)
            {
                return;
            }

            dragging = false;
            if (viewport.HasPointerCapture(evt.pointerId))
            {
                viewport.ReleasePointer(evt.pointerId);
            }
        }

        private void CenterOnPlayer()
        {
            PlayerController player = PlayerController.Local;
            SweepWorld world = SweepWorld.Instance;
            if (player == null || world == null || !world.Ready)
            {
                return;
            }

            Vector2 uv = ToMap(world.Data, player.transform.position);
            float size = frameSize * zoom;
            pan = new Vector2(frameSize * 0.5f - uv.x * size, frameSize * 0.5f - uv.y * size);
            ApplyView();
        }

        private void ApplyView()
        {
            if (content == null)
            {
                return;
            }

            float size = frameSize * zoom;
            pan.x = Mathf.Clamp(pan.x, frameSize - size, 0f);
            pan.y = Mathf.Clamp(pan.y, frameSize - size, 0f);
            content.style.width = size;
            content.style.height = size;
            content.style.left = pan.x;
            content.style.top = pan.y;

            // Cell names only once the cells are big enough to read them.
            float cellPixels = size / GridCells;
            for (int i = 0; i < GridCells * GridCells && i < labels.childCount; i++)
            {
                labels[i].style.display = cellPixels >= 30f ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        // ------------------------------------------------------------------ drawing

        private static void DrawGrid(MeshGenerationContext context)
        {
            Rect rect = context.visualElement.contentRect;
            if (rect.width < 1f)
            {
                return;
            }

            Painter2D painter = context.painter2D;
            painter.strokeColor = new Color(0f, 0f, 0f, 0.4f);
            painter.lineWidth = 1f;
            painter.BeginPath();
            for (int i = 1; i < GridCells; i++)
            {
                float x = Mathf.Round(rect.width * i / GridCells) + 0.5f;
                float y = Mathf.Round(rect.height * i / GridCells) + 0.5f;
                painter.MoveTo(new Vector2(x, 0f));
                painter.LineTo(new Vector2(x, rect.height));
                painter.MoveTo(new Vector2(0f, y));
                painter.LineTo(new Vector2(rect.width, y));
            }

            painter.Stroke();
        }

        private static void DrawPeak(MeshGenerationContext context)
        {
            Rect rect = context.visualElement.contentRect;
            Painter2D painter = context.painter2D;
            painter.BeginPath();
            painter.MoveTo(new Vector2(rect.width * 0.5f, 0f));
            painter.LineTo(new Vector2(rect.width, rect.height));
            painter.LineTo(new Vector2(0f, rect.height));
            painter.ClosePath();
            painter.fillColor = new Color(0.96f, 0.94f, 0.88f);
            painter.Fill();
            painter.strokeColor = new Color(0f, 0f, 0f, 0.7f);
            painter.lineWidth = 1f;
            painter.Stroke();
        }

        private static void DrawMarker(MeshGenerationContext context)
        {
            Rect rect = context.visualElement.contentRect;
            float w = rect.width;
            float h = rect.height;
            Painter2D painter = context.painter2D;
            painter.BeginPath();
            painter.MoveTo(new Vector2(w * 0.5f, 0f));
            painter.LineTo(new Vector2(w * 0.92f, h));
            painter.LineTo(new Vector2(w * 0.5f, h * 0.74f));
            painter.LineTo(new Vector2(w * 0.08f, h));
            painter.ClosePath();
            painter.fillColor = new Color(0.95f, 0.55f, 0.2f);
            painter.Fill();
            painter.strokeColor = new Color(0.08f, 0.05f, 0.02f, 0.9f);
            painter.lineWidth = 1.5f;
            painter.Stroke();
        }
    }
}
