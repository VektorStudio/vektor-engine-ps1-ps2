using System.Globalization;
using System.Numerics;

namespace Ps1Engine.Core.Scene;

public enum TransformMode
{
    Move,
    Rotate,
    Scale,
}

/// <summary>Restrição de eixo durante a transformação: nenhuma, um eixo (X/Y/Z) ou um plano (Shift + eixo = tudo menos ele).</summary>
public enum AxisLock
{
    None,
    X,
    Y,
    Z,
    PlaneX,
    PlaneY,
    PlaneZ,
}

/// <summary>
/// Transformação interativa do Blender (G mover, R girar, S escalar), conferida no mapa "Transform Modal Map" do
/// keymap do Blender: X/Y/Z travam o eixo, Shift + X/Y/Z travam o plano, números digitados definem o valor exato,
/// Ctrl encaixa (0,1 m; 5° como o padrão do Blender; escala 0,1), Ctrl+Shift encaixa fino (0,01 m; 1°; 0,01).
/// Enter/clique confirma; Esc/botão direito cancela e devolve tudo como estava. Os eixos são os do PS1 (Y vertical,
/// para baixo), os mesmos do jogo.
/// <para>Esta base calcula o deslocamento, o giro e a escala a partir do mouse e das teclas; as classes filhas
/// aplicam em objetos (<see cref="TransformSession"/>, Modo Objeto) ou em vértices (<see cref="MeshTransformSession"/>,
/// Modo Edição).</para>
/// </summary>
public abstract class TransformSessionBase
{
    private readonly OrbitCamera _cam;
    private readonly float _w, _h;
    private readonly float _startX, _startY;
    private float _mouseX, _mouseY;
    private Vector3 _pivot;
    private ScreenPoint _pivotScreen;

    protected TransformSessionBase(OrbitCamera cam, float width, float height, TransformMode mode, float mouseX, float mouseY)
    {
        _cam = cam;
        _w = width;
        _h = height;
        Mode = mode;
        _startX = _mouseX = mouseX;
        _startY = _mouseY = mouseY;
    }

    public TransformMode Mode { get; }
    public AxisLock Lock { get; private set; } = AxisLock.None;
    public string Typed { get; private set; } = string.Empty;
    public bool Snap { get; set; }
    public bool FineSnap { get; set; }
    public bool VertexSnap { get; set; }
    public Func<float, float, Vector3?>? VertexSnapLookup { get; set; }

    /// <summary>
    /// Direção livre usada quando não há trava X/Y/Z (no mundo, normalizada). É a normal das faces depois de
    /// extrudar (E): como no Blender, o novo pedaço sai na direção da face.
    /// </summary>
    public Vector3? ConstraintAxis { get; set; }

    /// <summary>O encaixe pelas caixas e as guias (item 44): liga e desliga com Shift+Tab, como o ímã do Blender.</summary>
    public bool EncaixeAtivo { get; set; }

    /// <summary>As guias do último movimento (para o viewport desenhar).</summary>
    public IReadOnlyList<GuiaEncaixe> Guias { get; private set; } = [];

    /// <summary>O último movimento juntou faces ou alinhou algo (para o som curto do viewport).</summary>
    public bool Encaixou { get; private set; }

    public const float MoveSnap = 0.1f, MoveSnapFine = 0.01f;
    public const float RotateSnap = 5f, RotateSnapFine = 1f;
    public const float ScaleSnap = 0.1f, ScaleSnapFine = 0.01f;

    /// <summary>Há algo para transformar (objetos ou vértices selecionados).</summary>
    public abstract bool HasTargets { get; }

    /// <summary>Texto para a barra de status (ex.: "Mover X: 2,000 m").</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>Rótulo do passo no histórico.</summary>
    protected string UndoLabel => Mode switch { TransformMode.Move => "Mover", TransformMode.Rotate => "Girar", _ => "Escalar" };

    /// <summary>Chamado pela classe filha no fim do construtor, com o pivô (centro) no mundo.</summary>
    protected void Start(Vector3 pivot)
    {
        _pivot = pivot;
        _pivotScreen = _cam.Project(pivot, _w, _h);
        Apply();
    }

    public void MouseMove(float x, float y)
    {
        _mouseX = x;
        _mouseY = y;
        Apply();
    }

    /// <summary>X/Y/Z: trava no eixo; apertar o mesmo eixo de novo destrava (no Blender alterna para local).</summary>
    public void SetLock(AxisLock l)
    {
        Lock = Lock == l ? AxisLock.None : l;
        Apply();
    }

    /// <summary>Teclas digitadas: dígitos, ponto/vírgula, sinal de menos, Backspace ("\b").</summary>
    public void Type(char c)
    {
        if (c == '\b')
        {
            if (Typed.Length > 0) Typed = Typed[..^1];
        }
        else if (c == '-')
        {
            Typed = Typed.StartsWith('-') ? Typed[1..] : "-" + Typed;
        }
        else if (char.IsDigit(c) || (c is '.' or ',' && !Typed.Contains('.', StringComparison.Ordinal)))
        {
            Typed += c == ',' ? '.' : c;
        }
        Apply();
    }

    private float? TypedValue =>
        Typed.Trim('-').Length > 0 && float.TryParse(Typed, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : null;

    /// <summary>Volta tudo ao estado do início.</summary>
    public abstract void Cancel();

    /// <summary>Confirma: registra no histórico (o estado inicial vira o "desfazer").</summary>
    public abstract void Confirm();

    protected abstract void ApplyMove(Vector3 delta);

    /// <summary>O encaixe do movimento (null = sem encaixe; o Modo Edição não tem).</summary>
    protected virtual ResultadoEncaixe? EncaixarMovimento(Vector3 delta, bool usarY) => null;

    protected abstract void ApplyRotate(Vector3 pivot, Vector3 axis, float degrees);

    protected abstract void ApplyScale(Vector3 pivot, Vector3 factor);

    protected abstract void NotifyChanged();

    protected static Vector3 AxisVector(AxisLock l) => l switch
    {
        AxisLock.X or AxisLock.PlaneX => Vector3.UnitX,
        AxisLock.Y or AxisLock.PlaneY => Vector3.UnitY,
        _ => Vector3.UnitZ,
    };

    private static float SnapTo(float v, float step) => MathF.Round(v / step) * step;

    private void Apply()
    {
        switch (Mode)
        {
            case TransformMode.Move: Move(); break;
            case TransformMode.Rotate: Rotate(); break;
            default: Scale(); break;
        }
        NotifyChanged();
    }

    private void Move()
    {
        Vector3 delta;
        float? typed = TypedValue;
        bool worldAxis = Lock is AxisLock.X or AxisLock.Y or AxisLock.Z;
        Vector3? lineAxis = worldAxis ? AxisVector(Lock) : Lock == AxisLock.None ? ConstraintAxis : null;
        if (typed is { } tv && lineAxis is { } ta)
        {
            delta = ta * tv;
        }
        else
        {
            // arrasto no plano da tela, na profundidade do pivô (o objeto acompanha o mouse)
            var (_, r, u) = _cam.Basis();
            float depth = Math.Max(_cam.NearPlane, _pivotScreen.Depth);
            float wpp = _cam.Orthographic ? _cam.WorldPerPixel(_h) : _cam.WorldPerPixel(_h) * depth / _cam.Distance;
            delta = (r * (_mouseX - _startX) - u * (_mouseY - _startY)) * wpp;
            if (lineAxis is { } a)
            {
                // ponto da linha do eixo (pelo pivô) mais perto do raio do mouse, no início e agora: exato em perspectiva
                var (o0, d0) = _cam.Ray(_startX, _startY, _w, _h);
                var (o1, d1) = _cam.Ray(_mouseX, _mouseY, _w, _h);
                if (ClosestOnLine(_pivot, a, o0, d0, out float t0) && ClosestOnLine(_pivot, a, o1, d1, out float t1))
                {
                    delta = a * (t1 - t0);
                }
                else
                {
                    delta = a * Vector3.Dot(delta, a); // eixo apontando para a câmera: usa o arrasto na tela
                }
            }
            else if (Lock is AxisLock.PlaneX or AxisLock.PlaneY or AxisLock.PlaneZ)
            {
                // move no plano que exclui o eixo: interseção do raio do mouse com o plano que passa pelo pivô
                Vector3 n = AxisVector(Lock);
                var (o0, d0) = _cam.Ray(_startX, _startY, _w, _h);
                var (o1, d1) = _cam.Ray(_mouseX, _mouseY, _w, _h);
                if (PlaneHit(o0, d0, _pivot, n, out Vector3 h0) && PlaneHit(o1, d1, _pivot, n, out Vector3 h1)) delta = h1 - h0;
                else delta -= n * Vector3.Dot(delta, n);
            }
        }
        if (Snap && typed == null)
        {
            float step = FineSnap ? MoveSnapFine : MoveSnap;
            delta = lineAxis is { } sa && !worldAxis
                ? sa * SnapTo(Vector3.Dot(delta, sa), step) // na normal: encaixa a distância andada
                : new Vector3(SnapTo(delta.X, step), SnapTo(delta.Y, step), SnapTo(delta.Z, step));
        }
        // o encaixe pelas caixas: só no arrasto livre (sem trava de eixo, sem o Ctrl da grade, sem número digitado)
        Guias = [];
        Encaixou = false;
        if (EncaixeAtivo && !Snap && typed == null && Lock is AxisLock.None or AxisLock.PlaneY && ConstraintAxis == null && EncaixarMovimento(delta, Lock == AxisLock.None) is { } enc)
        {
            delta = enc.Delta;
            Guias = enc.Guias;
            Encaixou = enc.Juntou || enc.Alinhou;
        }
        bool snappedVertex = false;
        if (VertexSnap && typed == null && VertexSnapLookup?.Invoke(_mouseX, _mouseY) is { } snapWorld)
        {
            Vector3 snapDelta = snapWorld - _pivot;
            if (lineAxis is { } vsa) snapDelta = vsa * Vector3.Dot(snapDelta, vsa);
            else if (Lock is AxisLock.PlaneX or AxisLock.PlaneY or AxisLock.PlaneZ)
            {
                Vector3 vn = AxisVector(Lock);
                snapDelta -= vn * Vector3.Dot(snapDelta, vn);
            }
            delta = snapDelta;
            Encaixou = true;
            snappedVertex = true;
        }
        ApplyMove(delta);
        Description = string.Create(CultureInfo.InvariantCulture, $"Mover{LockText()}: {delta.X:0.000}, {delta.Y:0.000}, {delta.Z:0.000} m{TypedText()}{(snappedVertex ? " [Snap Vértice]" : "")}");
    }

    private void Rotate()
    {
        // sem trava: gira em volta da linha de visão (como o Blender); com trava: em volta do eixo do mundo
        var (f, _, _) = _cam.Basis();
        Vector3 axis = Vector3.Normalize(Lock == AxisLock.None ? -f : AxisVector(Lock));
        float angle;
        if (TypedValue is { } tv)
        {
            angle = tv; // valor digitado: graus pela regra da mão direita em volta do eixo
        }
        else
        {
            // ângulo varrido pelo mouse em volta do pivô na tela (Y da tela cresce para baixo: horário positivo)
            float a0 = MathF.Atan2(_startY - _pivotScreen.Y, _startX - _pivotScreen.X);
            float a1 = MathF.Atan2(_mouseY - _pivotScreen.Y, _mouseX - _pivotScreen.X);
            float swept = (a1 - a0) * 180f / MathF.PI;
            if (swept > 180) swept -= 360;
            if (swept < -180) swept += 360;
            // o objeto acompanha o mouse: anti-horário na tela = positivo em volta de um eixo que aponta para a câmera
            angle = Vector3.Dot(axis, -f) >= 0 ? -swept : swept;
            if (Snap) angle = SnapTo(angle, FineSnap ? RotateSnapFine : RotateSnap);
        }
        ApplyRotate(_pivot, axis, angle);
        Description = string.Create(CultureInfo.InvariantCulture, $"Girar{LockText()}: {angle:0.0}°{TypedText()}");
    }

    private void Scale()
    {
        float factor;
        if (TypedValue is { } tv)
        {
            factor = tv;
        }
        else
        {
            float d0 = MathF.Max(1f, MathF.Sqrt(MathF.Pow(_startX - _pivotScreen.X, 2) + MathF.Pow(_startY - _pivotScreen.Y, 2)));
            float d1 = MathF.Sqrt(MathF.Pow(_mouseX - _pivotScreen.X, 2) + MathF.Pow(_mouseY - _pivotScreen.Y, 2));
            factor = d1 / d0;
            if (Snap) factor = SnapTo(factor, FineSnap ? ScaleSnapFine : ScaleSnap);
        }
        Vector3 k = Lock switch
        {
            AxisLock.X => new Vector3(factor, 1, 1),
            AxisLock.Y => new Vector3(1, factor, 1),
            AxisLock.Z => new Vector3(1, 1, factor),
            AxisLock.PlaneX => new Vector3(1, factor, factor),
            AxisLock.PlaneY => new Vector3(factor, 1, factor),
            AxisLock.PlaneZ => new Vector3(factor, factor, 1),
            _ => new Vector3(factor),
        };
        ApplyScale(_pivot, k);
        Description = string.Create(CultureInfo.InvariantCulture, $"Escalar{LockText()}: {k.X:0.000}, {k.Y:0.000}, {k.Z:0.000}{TypedText()}");
    }

    private string LockText() => Lock switch
    {
        AxisLock.None => ConstraintAxis != null && Mode == TransformMode.Move ? " (normal)" : string.Empty,
        AxisLock.PlaneX => " (plano YZ)",
        AxisLock.PlaneY => " (plano XZ)",
        AxisLock.PlaneZ => " (plano XY)",
        _ => " " + Lock,
    };

    private string TypedText() => Typed.Length > 0 ? $" [digitado: {Typed}]" : string.Empty;

    /// <summary>Parâmetro t do ponto P + t·A mais perto do raio O + s·D (falso se forem quase paralelos).</summary>
    private static bool ClosestOnLine(Vector3 p, Vector3 a, Vector3 o, Vector3 d, out float t)
    {
        t = 0;
        Vector3 w0 = p - o;
        float aa = Vector3.Dot(a, a), ad = Vector3.Dot(a, d), dd = Vector3.Dot(d, d);
        float den = aa * dd - ad * ad;
        if (MathF.Abs(den) < 1e-6f) return false;
        t = (ad * Vector3.Dot(d, w0) - dd * Vector3.Dot(a, w0)) / den;
        return true;
    }

    private static bool PlaneHit(Vector3 o, Vector3 d, Vector3 p, Vector3 n, out Vector3 hit)
    {
        hit = default;
        float den = Vector3.Dot(d, n);
        if (MathF.Abs(den) < 1e-6f) return false;
        float t = Vector3.Dot(p - o, n) / den;
        hit = o + d * t;
        return true;
    }
}

/// <summary>G/R/S do Modo Objeto: move, gira e escala os objetos selecionados (com pai: no espaço do pai).</summary>
public sealed class TransformSession : TransformSessionBase
{
    private readonly SceneDocument _doc;
    private readonly List<(SceneObject Obj, Vector3 Pos, Vector3 Rot, Vector3 Scale, Vector3 WorldPivot, Matrix4x4 ParentInv)> _start = [];

    public TransformSession(SceneDocument doc, OrbitCamera cam, float width, float height, TransformMode mode, float mouseX, float mouseY)
        : base(cam, width, height, mode, mouseX, mouseY)
    {
        _doc = doc;
        foreach (SceneObject o in doc.SelectedObjects.Where(o => !o.Hidden))
        {
            Matrix4x4 parentWorld = o.ParentId is { } p && doc.Find(p) is { } po ? doc.WorldMatrix(po) : Matrix4x4.Identity;
            Matrix4x4.Invert(parentWorld, out Matrix4x4 inv);
            _start.Add((o, o.Position, o.RotationDegrees, o.Scale, doc.WorldPosition(o), inv));
        }
        Start(_start.Count > 0 ? _start.Aggregate(Vector3.Zero, (s, x) => s + x.WorldPivot) / _start.Count : Vector3.Zero);
    }

    public bool HasObjects => _start.Count > 0;

    private (Caixa Movendo, List<Caixa> Outras, Caixa Sala)? _caixas;
    private bool _caixasFeitas;

    /// <summary>
    /// As caixas do começo: a dos selecionados juntos e as dos outros visíveis; no PS1 só os girados em múltiplos de 90°
    /// (item 44c). Sem caixa válida (um selecionado em diagonal, ou nada em volta), sem encaixe.
    /// </summary>
    protected override ResultadoEncaixe? EncaixarMovimento(Vector3 delta, bool usarY)
    {
        if (!_caixasFeitas)
        {
            _caixasFeitas = true;
            if (Mode == TransformMode.Move && _start.Count > 0 && _start.All(s => Encaixe.Alinhado90(s.Rot)))
            {
                Caixa mov = Caixa.Uniao(_start.Select(s => Encaixe.CaixaDoMundo(_doc, s.Obj)));
                var outras = _doc.Objects.Where(o => !o.Hidden && !_doc.IsSelected(o.Id) && !_doc.HasSelectedAncestor(o) && o.Mesh.Positions.Count > 0 && Encaixe.Alinhado90(o.RotationDegrees))
                    .Select(o => Encaixe.CaixaDoMundo(_doc, o)).ToList();
                if (outras.Count > 0) _caixas = (mov, outras, Caixa.Uniao(outras));
            }
        }
        return _caixas is { } c ? Encaixe.Calcular(c.Movendo, delta, c.Outras, c.Sala, usarY) : null;
    }

    public override bool HasTargets => HasObjects;

    public override void Cancel()
    {
        foreach (var s in _start)
        {
            s.Obj.Position = s.Pos;
            s.Obj.RotationDegrees = s.Rot;
            s.Obj.Scale = s.Scale;
        }
        _doc.NotifyChanged();
    }

    public override void Confirm()
    {
        var final = _start.Select(s => (s.Obj, s.Obj.Position, s.Obj.RotationDegrees, s.Obj.Scale)).ToList();
        Cancel(); // volta ao início para o instantâneo do desfazer guardar o estado anterior
        _doc.Checkpoint(UndoLabel);
        foreach (var (o, p, r, sc) in final)
        {
            o.Position = p;
            o.RotationDegrees = r;
            o.Scale = sc;
        }
        _doc.NotifyChanged();
    }

    protected override void NotifyChanged() => _doc.NotifyChanged();

    protected override void ApplyMove(Vector3 delta)
    {
        foreach (var s in _start)
        {
            // o deslocamento é no mundo; converte para o espaço do pai
            s.Obj.Position = s.Pos + Vector3.TransformNormal(delta, s.ParentInv);
        }
    }

    protected override void ApplyRotate(Vector3 pivot, Vector3 axis, float degrees)
    {
        Matrix4x4 rot = Matrix4x4.CreateFromAxisAngle(axis, degrees * MathF.PI / 180f);
        foreach (var s in _start)
        {
            var tmp = new SceneObject { Position = s.Pos, RotationDegrees = s.Rot, Scale = s.Scale };
            Matrix4x4.Invert(s.ParentInv, out Matrix4x4 parentWorld);
            Matrix4x4 world = tmp.LocalMatrix * parentWorld;
            // gira em volta do pivô no mundo
            Matrix4x4 newWorld = world * Matrix4x4.CreateTranslation(-pivot) * rot * Matrix4x4.CreateTranslation(pivot);
            SceneDocument.SetLocalFromMatrix(s.Obj, newWorld * s.ParentInv);
            s.Obj.Scale = s.Scale; // a decomposição não distingue escala negativa; mantém a escala original
        }
    }

    protected override void ApplyScale(Vector3 pivot, Vector3 factor)
    {
        foreach (var s in _start)
        {
            s.Obj.Scale = s.Scale * factor;
            // vários objetos: as posições também se afastam/aproximam do pivô comum
            if (_start.Count > 1)
            {
                Vector3 newWorld = pivot + (s.WorldPivot - pivot) * factor;
                s.Obj.Position = s.Pos + Vector3.TransformNormal(newWorld - s.WorldPivot, s.ParentInv);
            }
        }
    }
}
