using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Mjolnir.SDK.Animation;

/// <summary>
/// The skin of a mesh the game keeps unreadable, worked out from the outside. Half the beasts' meshes carry
/// <c>isReadable == false</c>, so neither their vertices nor their bone weights can be asked for; only
/// <see cref="SkinnedMeshRenderer.BakeMesh(Mesh)"/> gives a snapshot of the shape as the skeleton stands.
/// <para>
/// Under linear blend skinning a vertex sits at <c>Σ wᵢ · Mᵢ · bindᵢ · v</c>, so moving one bone by <c>D</c> — which moves
/// every bone under it with it — moves each vertex by <c>(Σ wⱼ over that bone's subtree) · D</c>. Bake the mesh once at rest,
/// then once per bone with that bone pushed aside, and each vertex's displacement divided by <c>D</c> is exactly the weight of
/// that bone's whole subtree. Take a bone's own weight away from its nearest ancestor's and the weights come out whole, not
/// guessed. One bake per bone and one more for the rest pose: tens of bakes per part, not thousands.
/// </para>
/// Nothing of the game is changed: every bone is put back where it stood, whatever happens.
/// </summary>
internal static class SkinRecovery
{
    private const float Push = 1f;        // metres a bone is pushed aside while it is measured
    private const float Smallest = 0.004f; // a weight under this is none
    private const int MostBones = 4;      // Unity's four weights per vertex

    /// <summary>A part's skin as it was read back: the shape at rest, the bones that hold it and their weights.</summary>
    public sealed record Skin(Mesh Mesh, Transform[] Bones, Matrix4x4[] Binds, BoneWeight[] Weights);

    /// <summary>
    /// Reads a part's skin back; null when it cannot be done (the part hangs under the bones it is held by, the bake gave
    /// nothing, or no vertex is held at all), and then the caller snaps the part on one bone instead.
    /// </summary>
    public static Skin? Read(SkinnedMeshRenderer renderer, Transform skeleton)
    {
        var bones = renderer.bones;
        if (bones == null || bones.Length == 0) return null;
        // The bake is in the renderer's own space: if the renderer hangs under the skeleton, pushing a bone moves that space
        // with it and the displacement reads as nothing.
        for (var t = renderer.transform; t != null; t = t.parent)
            if (t == skeleton)
                return null;

        var places = bones.Select(b => b != null ? b.position : Vector3.zero).ToArray();
        Mesh? rest = null;
        var scratch = new Mesh { name = "Mjolnir skin probe" };
        try
        {
            rest = new Mesh { name = renderer.sharedMesh != null ? renderer.sharedMesh.name : renderer.name };
            renderer.BakeMesh(rest);
            var at = rest.vertices;
            if (at == null || at.Length == 0) return null;

            // How far a vertex moves in the bake's own space when a bone is pushed one metre: the direction, and its length
            // squared, so a displacement along it divides out to a weight.
            var push = renderer.transform.InverseTransformVector(Vector3.right * Push);
            float square = Vector3.Dot(push, push);
            if (square < 1e-9f) return null;

            // Per bone, the weight of its whole subtree on every vertex.
            var subtree = new float[bones.Length][];
            for (int i = 0; i < bones.Length; i++)
            {
                subtree[i] = new float[at.Length];
                var bone = bones[i];
                if (bone == null) continue;
                bone.position = places[i] + Vector3.right * Push;
                renderer.BakeMesh(scratch);
                var moved = scratch.vertices;
                bone.position = places[i];
                if (moved == null || moved.Length != at.Length) continue;
                var row = subtree[i];
                for (int v = 0; v < at.Length; v++) row[v] = Vector3.Dot(moved[v] - at[v], push) / square;
            }

            // A bone's own weight is its subtree's less the subtrees of the bones nearest under it.
            var index = new Dictionary<IntPtr, int>();
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null) index.TryAdd(bones[i].Pointer, i);
            var weights = new float[bones.Length][];
            for (int i = 0; i < bones.Length; i++) weights[i] = (float[])subtree[i].Clone();
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) continue;
                int above = -1;
                for (var t = bones[i].parent; t != null; t = t.parent)
                    if (index.TryGetValue(t.Pointer, out int found))
                    {
                        above = found;
                        break;
                    }
                if (above < 0) continue;
                var mine = subtree[i];
                var theirs = weights[above];
                for (int v = 0; v < at.Length; v++) theirs[v] -= mine[v];
            }

            // The four heaviest bones a vertex hangs on, the rest dropped and the weights made to add up to one.
            var skin = new BoneWeight[at.Length];
            int held = 0;
            var best = new (int Bone, float Weight)[MostBones];
            for (int v = 0; v < at.Length; v++)
            {
                for (int k = 0; k < MostBones; k++) best[k] = (0, 0f);
                for (int i = 0; i < bones.Length; i++)
                {
                    float w = weights[i][v];
                    if (w <= Smallest) continue;
                    for (int k = 0; k < MostBones; k++)
                        if (w > best[k].Weight)
                        {
                            for (int j = MostBones - 1; j > k; j--) best[j] = best[j - 1];
                            best[k] = (i, w);
                            break;
                        }
                }
                float sum = best[0].Weight + best[1].Weight + best[2].Weight + best[3].Weight;
                if (sum <= Smallest) continue;
                held++;
                skin[v] = new BoneWeight
                {
                    boneIndex0 = best[0].Bone, weight0 = best[0].Weight / sum,
                    boneIndex1 = best[1].Bone, weight1 = best[1].Weight / sum,
                    boneIndex2 = best[2].Bone, weight2 = best[2].Weight / sum,
                    boneIndex3 = best[3].Bone, weight3 = best[3].Weight / sum,
                };
            }
            if (held * 2 < at.Length) return null; // most of it hangs on nothing: not a skin we read
            // A vertex no bone moved (the game's meshes have a few) would sit at the part's origin and draw as a spike: it
            // takes the skin of the held vertex nearest it.
            if (held < at.Length)
                for (int v = 0; v < at.Length; v++)
                {
                    if (skin[v].weight0 + skin[v].weight1 + skin[v].weight2 + skin[v].weight3 > Smallest) continue;
                    int near = -1;
                    float closest = float.MaxValue;
                    for (int o = 0; o < at.Length; o++)
                    {
                        if (skin[o].weight0 + skin[o].weight1 + skin[o].weight2 + skin[o].weight3 <= Smallest) continue;
                        float far = (at[o] - at[v]).sqrMagnitude;
                        if (far >= closest) continue;
                        closest = far;
                        near = o;
                    }
                    if (near >= 0) skin[v] = skin[near];
                }

            // The bake carries the shape in the renderer's own space **without its scale**, so the bind pose must not carry it
            // either: with the scale in it the skin put the dog at a hundredth of its size and the kyckling's body at a third,
            // beside its feathers at full size (the user saw both, 2026-11-30).
            var binds = new Matrix4x4[bones.Length];
            var toWorld = Matrix4x4.TRS(renderer.transform.position, renderer.transform.rotation, Vector3.one);
            for (int i = 0; i < bones.Length; i++)
                binds[i] = bones[i] != null ? bones[i].worldToLocalMatrix * toWorld : Matrix4x4.identity;
            var kept = rest;
            rest = null; // the caller's now
            return new Skin(kept, bones.ToArray(), binds, skin);
        }
        catch (Exception e)
        {
            SdkLog.Warn(GameAnimations.Source, $"Animations: the skin of {renderer.name} could not be read for the Mjolnir kit ({e.Message})");
            return null;
        }
        finally
        {
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null)
                    bones[i].position = places[i];
            Object.Destroy(scratch);
            if (rest != null) Object.Destroy(rest);
        }
    }
}
