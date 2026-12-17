using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    public partial class GameUI
    {
        static readonly Color[] AxisColors = {
            new Color32(235, 113, 93, 255), new Color32(131, 205, 129, 255), new Color32(111, 177, 243, 255)
        };
        readonly Vector2[] _axisDirections = new Vector2[3];
        readonly Button[] _handles = new Button[6];
        VisualElement _draftHandles;
        Vector3 _draftCenter;
        Entity _handleSite;
        uint _handleVersion;

        Button _heldArrow;
        int _pointer, _dragAxis, _dragSteps;
        bool _movedArrow;
        Vector2 _pressAt, _blocksPerPoint;
        Entity _movingSite;
        ConstructionRenderSystem _constructionView;

        public bool DraggingDraft => _heldArrow != null;
        public int3 DraftOffset(Entity site) => DraggingDraft && _movingSite == site ? _constructionView.Offset : int3.zero;

        public void CancelDraftDrag()
        {
            if (!DraggingDraft) return;
            var held = _heldArrow;
            _heldArrow = null;
            _constructionView.MovingSite = Entity.Null;
            _constructionView.Offset = default;
            if (held.HasPointerCapture(_pointer)) held.ReleasePointer(_pointer);
            if (ToolController.Instance != null) ToolController.Instance.Message = "";
        }

        void TrackArrow(Vector2 at)
        {
            var movement = at - _pressAt;
            if (!_movedArrow && movement.sqrMagnitude < 25) return;
            _movedArrow = true;
            int steps = Mathf.RoundToInt(Vector2.Dot(movement, _blocksPerPoint));
            if (steps == _dragSteps) return;
            _dragSteps = steps;
            int3 offset = default;
            offset[_dragAxis] = steps;
            _constructionView.Offset = offset;
            ToolController.Instance.Message = $"{"XYZ"[_dragAxis]} {steps:+0;-0;0} · Esc para cancelar";
        }

        void EnableArrowDrag(Button b, int axis, int sign)
        {
            b.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || DraggingDraft || ToolController.Instance == null) return;
                _constructionView = Em.World.GetExistingSystemManaged<ConstructionRenderSystem>();
                if (_constructionView == null) return;
                e.StopImmediatePropagation();
                _heldArrow = b;
                _pointer = e.pointerId;
                _dragAxis = axis;
                _movingSite = _constructionView.MovingSite = _site;
                _pressAt = e.position;
                _movedArrow = false;
                _dragSteps = 0;
                Vector3 unit = Vector3.zero;
                unit[axis] = 1;
                Vector3 v = _camera.WorldToViewportPoint(_draftCenter + unit) - _camera.WorldToViewportPoint(_draftCenter);
                Vector2 size = _tags.contentRect.size;
                float span = new Vector2(v.x * size.x, v.y * size.y).magnitude;
                _blocksPerPoint = _axisDirections[axis] / Mathf.Max(10f, span);
                b.CapturePointer(_pointer);
            }, TrickleDown.TrickleDown);
            b.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (b != _heldArrow || e.pointerId != _pointer) return;
                TrackArrow(e.position);
                e.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
            b.RegisterCallback<PointerUpEvent>(e =>
            {
                if (b != _heldArrow || e.pointerId != _pointer || e.button != 0) return;
                e.StopImmediatePropagation();
                TrackArrow(e.position);
                int steps = _movedArrow ? _dragSteps : sign;
                Entity site = _movingSite;
                CancelDraftDrag();
                if (steps != 0 && site == _site) ChangeDraft(axis, steps);
            }, TrickleDown.TrickleDown);
            b.RegisterCallback<PointerCaptureOutEvent>(e => { if (_heldArrow == b) CancelDraftDrag(); });
            b.RegisterCallback<PointerCancelEvent>(e => { if (_heldArrow == b) CancelDraftDrag(); });
            b.RegisterCallback<DetachFromPanelEvent>(_ => { if (_heldArrow == b) CancelDraftDrag(); });
        }

        void ChangeDraft(int axis, int sign)
        {
            var tools = ToolController.Instance;
            if (tools == null || _windowKind != "obra") return;
            int3 delta = default;
            if (axis < 3) delta[axis] = sign;
            tools.History.Begin(Em);
            var check = ConstructionApi.TransformDraft(Em, _site, delta, axis == 3 ? sign : 0);
            tools.History.End(Em);
            if (!check.Ok)
            {
                tools.Message = "Não dá para mover aqui. " + check;
                Sounds.Ui("error", 0.35f);
                return;
            }
            tools.Message = axis == 3 ? "Planta girada." : "Planta movida.";
            RenderWindow();
        }

        Button AxisButton(int axis, int sign)
        {
            string text = "XYZ"[axis] + (sign > 0 ? "+" : "−");
            var button = Cozy.Button(text, () => ChangeDraft(axis, sign), AxisColors[axis], 13);
            button.style.paddingLeft = button.style.paddingRight = 0;
            button.style.marginLeft = button.style.marginRight = button.style.marginTop = button.style.marginBottom = 0;
            button.style.width = 38;
            button.style.height = 30;
            return button;
        }

        void DraftControls()
        {
            var row = Cozy.Row(5);
            row.style.alignItems = Align.Center;
            row.Add(Cozy.Txt("Mover", 12, Cozy.Creme));
            for (int axis = 0; axis < 3; axis++)
            {
                var minus = AxisButton(axis, -1);
                minus.style.marginLeft = 10;
                minus.style.marginRight = 2;
                row.Add(minus);
                row.Add(AxisButton(axis, 1));
            }
            Add(row);
            var rotation = Cozy.Row(4);
            rotation.Add(Cozy.Button("Girar −90°", () => ChangeDraft(3, -1), Cozy.Honey, 12));
            rotation.Add(Cozy.Button("Girar +90°", () => ChangeDraft(3, 1), Cozy.Honey, 12));
            rotation.Add(Cozy.Button("Desfazer  Ctrl+Z", () => ToolController.Instance?.UndoDraft(), Cozy.CreamDark, 12));
            Add(rotation);
        }

        void MakeDraftHandles()
        {
            _draftHandles = new VisualElement { name = "draft-handles", pickingMode = PickingMode.Ignore };
            _draftHandles.style.position = Position.Absolute;
            _draftHandles.style.width = _draftHandles.style.height = 260;
            _tags.Add(_draftHandles);
            for (int i = 0; i < 6; i++)
            {
                var b = _handles[i] = AxisButton(i / 2, i % 2 == 0 ? -1 : 1);
                EnableArrowDrag(b, i / 2, i % 2 == 0 ? -1 : 1);
                b.tooltip = "Arraste para mover ou clique para avançar um bloco.";
                b.style.position = Position.Absolute;
                _draftHandles.Add(b);
            }
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int turn = sign;
                var b = Cozy.Button(turn > 0 ? "+90°" : "−90°", () => ChangeDraft(3, turn), Cozy.Honey, 12);
                b.name = turn > 0 ? "turn-plus" : "turn-minus";
                b.style.position = Position.Absolute;
                b.style.top = 10;
                b.style.left = turn > 0 ? 192 : 2;
                b.style.width = 60;
                b.style.height = 28;
                b.generateVisualContent += context =>
                {
                    var pen = context.painter2D;
                    pen.strokeColor = Cozy.Honey;
                    pen.lineWidth = 3;
                    pen.BeginPath();
                    pen.MoveTo(new Vector2(30 - 19 * turn, -5));
                    for (int j = 1; j <= 10; j++)
                    {
                        float a = Mathf.PI * j / 10;
                        pen.LineTo(new Vector2(30 - 19 * turn * Mathf.Cos(a), -5 - 12 * Mathf.Sin(a)));
                    }
                    pen.LineTo(new Vector2(30 + 11 * turn, -10));
                    pen.MoveTo(new Vector2(30 + 19 * turn, -5));
                    pen.LineTo(new Vector2(30 + 22 * turn, -14));
                    pen.Stroke();
                };
                _draftHandles.Add(b);
            }
            _draftHandles.generateVisualContent += context =>
            {
                var p = context.painter2D;
                var center = new Vector2(130, 130);
                for (int i = 0; i < 6; i++)
                {
                    var dir = _axisDirections[i / 2] * (i % 2 == 0 ? -1 : 1);
                    var normal = new Vector2(-dir.y, dir.x);
                    var tip = center + dir * (i / 2 == 1 ? 92 : 49);
                    p.strokeColor = AxisColors[i / 2];
                    p.lineWidth = 4;
                    p.BeginPath();
                    p.MoveTo(center + dir * 6);
                    p.LineTo(tip);
                    p.MoveTo(tip - dir * 10 + normal * 7);
                    p.LineTo(tip);
                    p.LineTo(tip - dir * 10 - normal * 7);
                    p.Stroke();
                }
            };
        }

        void UpdateDraftHandles()
        {
            if (_windowKind != "obra" || !WindowOpen || !_camera || !Em.HasComponent<ConstructionSite>(_site)
                || !Em.GetComponentData<ConstructionSite>(_site).Draft || Em.GetComponentData<ConstructionSite>(_site).Refund)
            {
                CancelDraftDrag();
                if (_draftHandles != null) _draftHandles.style.display = DisplayStyle.None;
                return;
            }
            if (_draftHandles == null || _draftHandles.parent != _tags) MakeDraftHandles();
            uint version = Em.GetComponentData<ConstructionSite>(_site).Version;
            if (_handleSite != _site || version != _handleVersion)
            {
                var tasks = Em.GetBuffer<BuildTask>(_site, true);
                if (tasks.Length == 0) { _draftHandles.style.display = DisplayStyle.None; return; }
                int3 lo = tasks[0].Voxel, hi = lo;
                foreach (var task in tasks) { lo = math.min(lo, task.Voxel); hi = math.max(hi, task.Voxel); }
                _draftCenter = (float3)(lo + hi + 1) * 0.5f;
                _handleSite = _site;
                _handleVersion = version;
            }
            if (DraggingDraft && _movingSite != _site) CancelDraftDrag();
            Vector3 center = _draftCenter + (Vector3)(float3)DraftOffset(_site);
            Vector3 screen = _camera.WorldToScreenPoint(center);
            if (screen.z <= 0) { _draftHandles.style.display = DisplayStyle.None; return; }
            Vector3 view = _camera.WorldToViewportPoint(center);
            var area = _tags.contentRect;
            Vector2 at = new Vector2(view.x * area.width, (1 - view.y) * area.height);
            at.x = Mathf.Clamp(at.x, 135, Mathf.Max(135, area.width - 135));
            at.y = Mathf.Clamp(at.y, 148, Mathf.Max(148, area.height - 225));
            _draftHandles.style.display = DisplayStyle.Flex;
            _draftHandles.style.left = at.x - 130;
            _draftHandles.style.top = at.y - 130;
            for (int axis = 0; axis < 3; axis++)
            {
                Vector3 step = Vector3.zero;
                step[axis] = 1;
                Vector3 d = _camera.WorldToScreenPoint(center + step) - screen;
                Vector2 dir = new Vector2(d.x, -d.y).normalized;
                if (dir.sqrMagnitude < 0.1f) dir = Vector2.up;
                if ((_axisDirections[axis] - dir).sqrMagnitude > 0.00001f) _draftHandles.MarkDirtyRepaint();
                _axisDirections[axis] = dir;
                Vector2 offset = dir * (axis == 1 ? 115 : 72);
                for (int j = 0; j < 2; j++)
                {
                    var b = _handles[axis * 2 + j];
                    b.style.left = 111 + (j == 0 ? -offset.x : offset.x);
                    b.style.top = 115 + (j == 0 ? -offset.y : offset.y);
                }
            }
        }
    }
}
