using System.Numerics;

namespace Ps1Engine.Core.Assets.Model;

public readonly record struct TriangleFace(int I0, int I1, int I2, int MaterialId, Vector3 Normal);

/// <summary>
/// Textura de uma face no TMD (triângulo plano com textura, modo 0x24): UV em texels dentro da página de textura,
/// CBA (paleta: y &lt;&lt; 6 | x &gt;&gt; 4) e TSB (página: x/64, y/256, modo de cor), como no comando da GPU.
/// </summary>
public readonly record struct FaceTexture(byte U0, byte V0, byte U1, byte V1, byte U2, byte V2, ushort Cba, ushort Tsb);

public readonly record struct BoneKeyframe(Vector3 Translation, Quaternion Rotation);

public sealed class MeshData
{
    public List<Vector3> Positions { get; set; } = [];
    public List<Vector3> Normals { get; set; } = [];
    public List<Vector2> Uvs { get; set; } = [];
    public List<Vector4> Colors { get; set; } = []; // R, G, B, A (0.0f a 1.0f) por vértice
    public List<Vector4> FaceColors { get; set; } = []; // cor por triângulo (tem prioridade sobre Colors no TMD)
    public List<FaceTexture?> FaceTextures { get; set; } = []; // textura por triângulo (null = lisa)
    public List<byte> FaceBlend { get; set; } = []; // DT-421: a mistura por triângulo (0 = opaco; 1..4 = o ABR + 1); vazio = tudo opaco
    public List<TriangleFace> Triangles { get; set; } = [];
}

public sealed class RigidMeshNode
{
    public string BoneName { get; set; } = string.Empty;
    public int BoneIndex { get; set; }
    public Vector3 PivotOffset { get; set; }
    public MeshData Mesh { get; set; } = new();
}

public sealed class SkeletonBone
{
    public int Index { get; set; }
    public string Name { get; set; } = string.Empty;
    public int ParentIndex { get; set; } = -1; // -1 para raiz (ParentIndex < Index)
    public Matrix4x4 BindPoseLocal { get; set; } = Matrix4x4.Identity;
}

public sealed class AnimationTrack
{
    public string Name { get; set; } = string.Empty;
    public float FrameRate { get; set; } = 30.0f;
    public int FrameCount { get; set; }
    public List<BoneKeyframe[]> Frames { get; set; } = [];
}

public sealed class PortalData
{
    public string Name { get; set; } = string.Empty;
    public Vector3[] Vertices { get; set; } = new Vector3[4];
    public string TargetCellId { get; set; } = string.Empty;
}

public sealed class CameraTriggerData
{
    public string Name { get; set; } = string.Empty;
    public Vector3 BoxMin { get; set; }
    public Vector3 BoxMax { get; set; }
    public Vector3 TargetCamPos { get; set; }
    public Vector3 TargetLookAt { get; set; }
    public float Fov { get; set; } = 60.0f;
}

public sealed class IntermediateModel
{
    public string ModelId { get; set; } = string.Empty;
    public MeshData? VisualMesh { get; set; }
    public MeshData? CollisionHull { get; set; }
    public List<RigidMeshNode> RigidNodes { get; set; } = [];
    public List<SkeletonBone> Bones { get; set; } = [];
    public Dictionary<string, AnimationTrack> Animations { get; set; } = [];
    public List<PortalData> Portals { get; set; } = [];
    public List<CameraTriggerData> CameraTriggers { get; set; } = [];
}
