using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

// Editor tool for swapping the Stalker's model (2026-12-02):
//   Lostlight > Stalker > Relink Mesh Bones By Name
// Select the Stalker's skinned mesh object (for example "Plane") and run it. It reads, from the model file the
// mesh comes from, which bones the mesh is skinned to and in which order, and links the mesh to the bones with
// the same names under the Stalker (the parent with StalkerMove). Use it after replacing the
// armature or the mesh by hand: copying a mesh and an armature separately leaves the mesh's bone list empty,
// and a skinned mesh without bones is not drawn. Undo works.
public static class StalkerModelTools
{
    [MenuItem("Lostlight/Stalker/Relink Mesh Bones By Name")]
    public static void RelinkSelected()
    {
        var go = Selection.activeGameObject;
        var smr = go != null ? go.GetComponent<SkinnedMeshRenderer>() : null;
        if (smr == null || smr.sharedMesh == null)
        {
            Debug.LogError("[StalkerModel] Select the object with the Stalker's Skinned Mesh Renderer (with its Mesh set) first.");
            return;
        }

        // The same mesh's renderer in the model file: its bones give the names and order the mesh expects.
        string modelPath = AssetDatabase.GetAssetPath(smr.sharedMesh);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        SkinnedMeshRenderer source = null;
        if (model != null)
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (r.sharedMesh == smr.sharedMesh) { source = r; break; }
        if (source == null)
        {
            Debug.LogError($"[StalkerModel] No Skinned Mesh Renderer using mesh '{smr.sharedMesh.name}' found in '{modelPath}'.");
            return;
        }

        // Bones are looked up by name under the Stalker (the parent with StalkerMove; otherwise the top-level object).
        var stalker = smr.GetComponentInParent<StalkerMove>(true);
        Transform top = stalker != null ? stalker.transform : smr.transform.root;
        var byName = new Dictionary<string, Transform>();
        var duplicates = new HashSet<string>();
        foreach (var t in top.GetComponentsInChildren<Transform>(true))
        {
            if (byName.ContainsKey(t.name)) duplicates.Add(t.name);
            else byName[t.name] = t;
        }

        var report = new StringBuilder($"[StalkerModel] '{smr.name}' under '{top.name}', mesh '{smr.sharedMesh.name}' from {modelPath}\n");
        var wanted = source.bones;
        var bones = new Transform[wanted.Length];
        int missing = 0;
        for (int i = 0; i < wanted.Length; i++)
        {
            string name = wanted[i] != null ? wanted[i].name : null;
            if (name != null && byName.TryGetValue(name, out var t)) bones[i] = t;
            else { missing++; report.AppendLine($"  MISSING bone {i}: '{name}' is not under '{top.name}'"); }
            if (name != null && duplicates.Contains(name)) report.AppendLine($"  WARNING: more than one object is called '{name}'; the first was used. Delete the old armature.");
        }

        Transform root = null;
        if (source.rootBone != null && !byName.TryGetValue(source.rootBone.name, out root))
            report.AppendLine($"  MISSING root bone '{source.rootBone.name}'");

        if (missing > 0)
        {
            report.AppendLine("Nothing changed. Make sure the new armature is under the Stalker with its bone names unchanged.");
            Debug.LogError(report.ToString());
            return;
        }

        Undo.RecordObject(smr, "Relink Stalker mesh bones");
        smr.bones = bones;
        smr.rootBone = root;
        smr.localBounds = source.localBounds;   // the old mesh's bounds would cull the new one wrongly
        PrefabUtility.RecordPrefabInstancePropertyModifications(smr);
        EditorUtility.SetDirty(smr);

        report.AppendLine($"  Linked {bones.Length} bones, root bone '{(root != null ? root.name : "none")}', bounds from the model.");
        report.AppendLine($"  Mesh object scale: here {smr.transform.localScale}, in the model {source.transform.localScale}; rotation here {smr.transform.localEulerAngles}, in the model {source.transform.localEulerAngles}.");
        if (duplicates.Count > 0) report.AppendLine("  Some names occur twice (see warnings): an old armature is probably still there.");
        report.AppendLine("Save the scene.");
        Debug.Log(report.ToString());
    }

    // Lostlight > Stalker > Match Armature To Model: select the Stalker's Armature (or any object under the Stalker
    // that also exists in the model, by name). Its local position, rotation and scale are set to the model file's
    // values, read from the file the Stalker's skinned mesh comes from. No temporary copy of the model is needed.
    [MenuItem("Lostlight/Stalker/Match Armature To Model")]
    public static void MatchSelectedToModel()
    {
        var target = Selection.activeTransform;
        var stalker = target != null ? target.GetComponentInParent<StalkerMove>(true) : null;
        if (target == null || stalker == null || target == stalker.transform)
        {
            Debug.LogError("[StalkerModel] Select the Armature under the Stalker (the object with StalkerMove) first.");
            return;
        }
        var smr = stalker.GetComponentInChildren<SkinnedMeshRenderer>(true);
        string modelPath = smr != null && smr.sharedMesh != null ? AssetDatabase.GetAssetPath(smr.sharedMesh) : null;
        var model = modelPath != null ? AssetDatabase.LoadAssetAtPath<GameObject>(modelPath) : null;
        if (model == null)
        {
            Debug.LogError("[StalkerModel] The Stalker's skinned mesh has no model file to read from.");
            return;
        }
        Transform source = null;
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
            if (t != model.transform && t.name == target.name) { source = t; break; }
        if (source == null)
        {
            Debug.LogError($"[StalkerModel] '{target.name}' is not in {modelPath}.");
            return;
        }

        Undo.RecordObject(target, "Match Stalker armature to model");
        string before = $"pos {target.localPosition}, rot {target.localEulerAngles}, scale {target.localScale}";
        target.localPosition = source.localPosition;
        target.localRotation = source.localRotation;
        target.localScale = source.localScale;
        PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        EditorUtility.SetDirty(target);
        Debug.Log($"[StalkerModel] '{target.name}' set from {modelPath}: pos {source.localPosition}, rot {source.localEulerAngles}, scale {source.localScale} (was {before}). Save the scene.");
    }

    // Lostlight > Stalker > Find And Place Mesh: select the Stalker (or anything under it). Poses the skinned mesh
    // as it is drawn now, reports where it is and how big it is, then moves the Armature (which carries the mesh)
    // so the body's bottom centre stands on the ground right under the Stalker. Rotation and scale are not touched.
    [MenuItem("Lostlight/Stalker/Find And Place Mesh")]
    public static void FindAndPlaceMesh()
    {
        var sel = Selection.activeTransform;
        var stalker = sel != null ? sel.GetComponentInParent<StalkerMove>(true) : null;
        if (stalker == null) stalker = Object.FindAnyObjectByType<StalkerMove>(FindObjectsInactive.Include);
        if (stalker == null) { Debug.LogError("[StalkerModel] No StalkerMove in the open scene."); return; }
        var smr = stalker.GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (smr == null || smr.sharedMesh == null) { Debug.LogError("[StalkerModel] The Stalker has no skinned mesh."); return; }

        var report = new StringBuilder($"[StalkerModel] Stalker '{stalker.name}' at {stalker.transform.position}, scale {stalker.transform.lossyScale}\n");
        int nullBones = 0;
        foreach (var b in smr.bones) if (b == null) nullBones++;
        report.AppendLine($"  Mesh '{smr.sharedMesh.name}' on '{smr.name}': {smr.bones.Length} bones ({nullBones} empty), {smr.sharedMesh.bindposes.Length} bind poses, root bone '{(smr.rootBone != null ? smr.rootBone.name : "none")}', enabled {smr.enabled}, active {smr.gameObject.activeInHierarchy}");
        if (nullBones > 0 || smr.bones.Length != smr.sharedMesh.bindposes.Length)
        {
            report.AppendLine("  The bone list does not fit the mesh: run Lostlight > Stalker > Relink Mesh Bones By Name on the mesh object first.");
            Debug.LogError(report.ToString());
            return;
        }

        // The mesh as it is drawn now, in world space.
        var baked = new Mesh();
        smr.BakeMesh(baked, true);
        var vertices = baked.vertices;
        Object.DestroyImmediate(baked);
        if (vertices.Length == 0) { Debug.LogError("[StalkerModel] The mesh has no vertices."); return; }
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        Transform mt = smr.transform;
        foreach (var v in vertices)
        {
            Vector3 w = mt.position + mt.rotation * v;   // BakeMesh with useScale already applied the scale
            min = Vector3.Min(min, w);
            max = Vector3.Max(max, w);
        }
        Vector3 size = max - min;
        Vector3 bottomCentre = new Vector3((min.x + max.x) * 0.5f, min.y, (min.z + max.z) * 0.5f);
        report.AppendLine($"  The body is drawn from {min} to {max}: size {size} m, bottom centre {bottomCentre}, {Vector3.Distance(bottomCentre, stalker.transform.position):0.0} m from the Stalker.");
        if (size.magnitude > 30f || size.magnitude < 0.3f)
            report.AppendLine("  WARNING: that size is not Stalker-sized; the model's scale is off (fix Scale Factor in the FBX import settings, Model tab).");

        Vector3 target = FeetPoint(stalker.transform, out string feetNote);

        // The mesh follows its bones, so moving the armature moves the body by the same amount.
        Transform armature = smr.rootBone != null ? smr.rootBone : smr.bones[0];
        while (armature.parent != null && armature.parent != stalker.transform) armature = armature.parent;
        if (armature.parent != stalker.transform) { Debug.LogError(report + "  The bones are not under the Stalker."); return; }
        Undo.RecordObject(armature, "Place Stalker mesh");
        armature.position += target - bottomCentre;
        PrefabUtility.RecordPrefabInstancePropertyModifications(armature);
        EditorUtility.SetDirty(armature);
        report.AppendLine($"  Moved '{armature.name}' by {target - bottomCentre}: the body's feet are now at {target} ({feetNote}). Its local position is now {armature.localPosition}. Check the facing (blue arrow), then save the scene.");
        Debug.Log(report.ToString());
    }

    // Lostlight > Stalker > Use Model Selected In Project: select the new model file (FBX) in the Project window
    // and run it. The whole model goes under the Stalker as one object (a model instance, so mesh and bones stay
    // linked exactly as imported, and a re-exported FBX updates it). The animation controller moves to the model's
    // Animator and StalkerMove.animator points to it (all Stalker code animates through that field); the Stalker's
    // own Animator is switched off. The old mesh and armature are switched off, not deleted. Finally the model is
    // stood on the ground under the Stalker. One Undo step undoes all of it.
    [MenuItem("Lostlight/Stalker/Use Model Selected In Project")]
    public static void UseSelectedModel()
    {
        var modelAsset = Selection.activeObject as GameObject;
        if (modelAsset == null || !AssetDatabase.Contains(modelAsset) || modelAsset.GetComponentInChildren<SkinnedMeshRenderer>(true) == null)
        {
            Debug.LogError("[StalkerModel] Select the model file (for example StalkerNewAnimRig.fbx) in the Project window first.");
            return;
        }
        var stalker = Object.FindAnyObjectByType<StalkerMove>(FindObjectsInactive.Include);
        if (stalker == null) { Debug.LogError("[StalkerModel] No StalkerMove in the open scene."); return; }
        Transform st = stalker.transform;

        Undo.SetCurrentGroupName("Use new Stalker model");
        int group = Undo.GetCurrentGroup();
        var report = new StringBuilder($"[StalkerModel] '{modelAsset.name}' put under '{stalker.name}'.\n");

        // The old body off (not deleted).
        foreach (Transform child in st)
        {
            bool oldBody = child.GetComponentInChildren<SkinnedMeshRenderer>(true) != null || child.name == "Armature";
            if (!oldBody || !child.gameObject.activeSelf) continue;
            Undo.RecordObject(child.gameObject, "Use new Stalker model");
            child.gameObject.SetActive(false);
            report.AppendLine($"  Switched off old '{child.name}' (delete it once the new model is right).");
        }

        // The new model, whole.
        var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, st.gameObject.scene);
        Undo.RegisterCreatedObjectUndo(model, "Use new Stalker model");
        model.name = "Model";
        model.transform.SetParent(st, false);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one;

        // Animation: the controller on the model's Animator, StalkerMove pointing to it.
        var oldAnimator = stalker.animator != null ? stalker.animator : stalker.GetComponent<Animator>();
        var newAnimator = model.GetComponent<Animator>();
        if (newAnimator == null) newAnimator = Undo.AddComponent<Animator>(model);
        Undo.RecordObject(newAnimator, "Use new Stalker model");
        if (oldAnimator != null)
        {
            newAnimator.runtimeAnimatorController = oldAnimator.runtimeAnimatorController;
            newAnimator.applyRootMotion = oldAnimator.applyRootMotion;
            newAnimator.cullingMode = oldAnimator.cullingMode;
            newAnimator.updateMode = oldAnimator.updateMode;
            if (oldAnimator.gameObject != model)
            {
                Undo.RecordObject(oldAnimator, "Use new Stalker model");
                oldAnimator.enabled = false;
                report.AppendLine($"  Controller '{(oldAnimator.runtimeAnimatorController != null ? oldAnimator.runtimeAnimatorController.name : "none")}' moved to the model's Animator; the Animator on '{oldAnimator.name}' is switched off.");
            }
        }
        var so = new SerializedObject(stalker);
        so.FindProperty("animator").objectReferenceValue = newAnimator;
        so.ApplyModifiedProperties();
        report.AppendLine("  StalkerMove.animator now points to the model's Animator.");

        // Stand it on the ground under the Stalker.
        var smr = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
        var baked = new Mesh();
        smr.BakeMesh(baked, true);
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        foreach (var v in baked.vertices)
        {
            Vector3 w = smr.transform.position + smr.transform.rotation * v;
            min = Vector3.Min(min, w); max = Vector3.Max(max, w);
        }
        Object.DestroyImmediate(baked);
        Vector3 size = max - min;
        Vector3 bottomCentre = new Vector3((min.x + max.x) * 0.5f, min.y, (min.z + max.z) * 0.5f);
        Vector3 target = FeetPoint(st, out string feetNote);
        model.transform.position += target - bottomCentre;
        report.AppendLine($"  Body size {size} m (the Stalker's scale {st.lossyScale.x:0.##} included); moved by {target - bottomCentre} so its feet are at {target} ({feetNote}).");
        if (size.magnitude > 30f || size.magnitude < 0.3f)
            report.AppendLine("  WARNING: not Stalker-sized; set Scale Factor in the FBX import settings (Model tab) and scale the Model object back to 1.");
        report.AppendLine("  Next: check the facing (rotate 'Model' around Y so it faces the Stalker's blue arrow), move the Rig Builder and Rig onto 'Model' if you use them, then save the scene.");

        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject = model;
        Debug.Log(report.ToString());
    }

    // Where the feet belong. With a NavMeshAgent the Stalker's pivot is what the agent puts on the NavMesh in play
    // (raised by Base Offset), so the feet go at the pivot, not on the ground under it: in the scene the Stalker may
    // float above the ground and drops onto the NavMesh when the game starts (2026-12-03: feet placed on the
    // ground in the scene ended up about 1.8 m underground in play). Without an agent: the ground under it.
    static Vector3 FeetPoint(Transform stalker, out string note)
    {
        var agent = stalker.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (agent != null)
        {
            note = $"the Stalker's pivot, minus the agent's Base Offset {agent.baseOffset}";
            return stalker.position - Vector3.up * agent.baseOffset;
        }
        float groundY = stalker.position.y, best = float.MaxValue;
        foreach (var h in Physics.RaycastAll(stalker.position + Vector3.up * 50f, Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(stalker) && h.distance < best) { best = h.distance; groundY = h.point.y; }
        note = best < float.MaxValue ? "the ground under the Stalker" : "no ground found, the Stalker's height";
        return new Vector3(stalker.position.x, groundY, stalker.position.z);
    }

    [MenuItem("Lostlight/Stalker/Use Model Selected In Project", true)]
    static bool CanUseModel() => Selection.activeObject is GameObject g && AssetDatabase.Contains(g);

    [MenuItem("Lostlight/Stalker/Relink Mesh Bones By Name", true)]
    static bool CanRelink() => Selection.activeGameObject != null && Selection.activeGameObject.GetComponent<SkinnedMeshRenderer>() != null;
}
