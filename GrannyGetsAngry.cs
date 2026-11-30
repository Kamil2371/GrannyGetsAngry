using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(GrannyGetsAngry), "Granny Gets Angry", "0.3.1", "ModAuthor")]

public class GrannyGetsAngry : MelonMod
{
    private HarmonyLib.Harmony _harmony;
    private object _granny;
    private bool _active;
    private bool _pending;
    private bool _pendingWarned;
    private float _expiresAt;
    private float _pendingUntil;
    private bool _lastPickupDropState;
private const float Multiplier = 1.5f;
    private const float Duration = 5f;

    private readonly List<MemberInfo> _speedMembers = new List<MemberInfo>();
    private readonly Dictionary<MemberInfo, float> _originalSpeeds =
        new Dictionary<MemberInfo, float>();

    private readonly List<EyeSnapshot> _eyeSnapshots = new List<EyeSnapshot>();
    private readonly HashSet<int> _savedMaterials = new HashSet<int>();

    private static readonly string[] SpeedNames =
    {
        "grannysFollowSpeed",
        "grannysAnimFollowSpeed",
        "walkSpeed",
        "walkAnimSpeed",
        "speed",
        "grannysVarSpeed",
        "grannysAnimSpeed"
    };

    private class EyeSnapshot
    {
        public Material Material;
        public Color Color;
        public Color Emission;
        public bool HasColor;
        public bool HasEmission;
    }

    public override void OnInitializeMelon()
    {
        Instance = this;
        LoggerInstance.Msg("[GGA] v0.3.1 initializing.");

        try
        {
            _harmony = new HarmonyLib.Harmony("local.granny.getsangry.v030");

            MethodInfo dropPostfix = typeof(GrannyGetsAngry).GetMethod(
                nameof(DropPostfix),
                BindingFlags.Static | BindingFlags.NonPublic);

            MethodInfo pickupPostfix = typeof(GrannyGetsAngry).GetMethod(
                nameof(PickupUpdatePostfix),
                BindingFlags.Static | BindingFlags.NonPublic);
MethodInfo grannyPostfix = typeof(GrannyGetsAngry).GetMethod(
                nameof(GrannyUpdatePostfix),
                BindingFlags.Static | BindingFlags.NonPublic);

            int dropPatches = 0;
            int grannyPatches = 0;

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException e)
                {
                    types = e.Types.Where(t => t != null).ToArray();
                }
                catch { continue; }

                foreach (Type type in types)
                {
                    if (type == null) continue;

                    string typeName = type.Name;
                    bool isDropType =
                        typeName.Equals("dropObjects", StringComparison.OrdinalIgnoreCase) ||
                        typeName.Equals("InventoryController", StringComparison.OrdinalIgnoreCase) ||
                        typeName.Equals("PickUp", StringComparison.OrdinalIgnoreCase) ||
                        typeName.Equals("PickUpNew", StringComparison.OrdinalIgnoreCase);

                    if (isDropType)
                    {
                        foreach (MethodInfo method in type.GetMethods(
                            BindingFlags.Instance | BindingFlags.Static |
                            BindingFlags.Public | BindingFlags.NonPublic |
                            BindingFlags.DeclaredOnly))
                        {
                            string mn = method.Name;

                            if (typeName.Equals("PickUp", StringComparison.OrdinalIgnoreCase)
                                && mn.Equals("Update", StringComparison.OrdinalIgnoreCase))
                            {
                                try
                                {
                                    _harmony.Patch(method, postfix: new HarmonyMethod(pickupPostfix));
                                    LoggerInstance.Msg("[GGA] PICKUP UPDATE PATCH OK: " +
                                        type.FullName + "::" + method.Name);
                                    dropPatches++;
                                }
                                catch (Exception ex)
                                {
                                    LoggerInstance.Warning("[GGA] PICKUP UPDATE PATCH FAILED: " +
                                        type.FullName + "::" + method.Name + " | " + ex.Message);
                                }

                                continue;
                            }

                            bool candidate =
                                (typeName.Equals("dropObjects", StringComparison.OrdinalIgnoreCase)
                                    && mn.Equals("TaskOnClick", StringComparison.OrdinalIgnoreCase))
                                || (!mn.StartsWith("get_", StringComparison.OrdinalIgnoreCase)
                                    && !mn.StartsWith("set_", StringComparison.OrdinalIgnoreCase)
                                    && mn.IndexOf("drop", StringComparison.OrdinalIgnoreCase) >= 0);

                            if (!candidate || method.IsAbstract || method.ContainsGenericParameters)
                                continue;

                            try
                            {
                                _harmony.Patch(method, postfix: new HarmonyMethod(dropPostfix));
                                LoggerInstance.Msg("[GGA] DROP PATCH OK: " +
                                    type.FullName + "::" + method.Name);
                                dropPatches++;
                            }
                            catch (Exception ex)
                            {
                                LoggerInstance.Warning("[GGA] DROP PATCH FAILED: " +
                                    type.FullName + "::" + method.Name + " | " + ex.Message);
                            }
                        }
                    }

                    if (typeName.Equals("EnemyAIGranny", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (MethodInfo method in type.GetMethods(
                            BindingFlags.Instance | BindingFlags.Public |
                            BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        {
                            if (method.Name != "Update" &&
                                method.Name != "LateUpdate" &&
                                method.Name != "FixedUpdate")
                                continue;

                            try
                            {
                                _harmony.Patch(method, postfix: new HarmonyMethod(grannyPostfix));
                                LoggerInstance.Msg("[GGA] GRANNY UPDATE PATCH OK: " +
                                    type.FullName + "::" + method.Name);
                                grannyPatches++;
                            }
                            catch (Exception ex)
                            {
                                LoggerInstance.Warning("[GGA] GRANNY PATCH FAILED: " +
                                    method.Name + " | " + ex.Message);
                            }
                        }
                    }
                }
            }

            LoggerInstance.Msg("[GGA] Drop hooks installed: " + dropPatches);
            LoggerInstance.Msg("[GGA] Granny update hooks installed: " + grannyPatches);

            // GGA INVENTORY UPDATE DROP MONITOR
            try
            {
                Type ggaInventoryType = null;
                foreach (Assembly ggaAssembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try
                    {
                        ggaInventoryType = ggaAssembly.GetTypes().FirstOrDefault(
                            t => t != null && t.Name == "InventoryController");
                    }
                    catch (ReflectionTypeLoadException ggaEx)
                    {
                        ggaInventoryType = ggaEx.Types.FirstOrDefault(
                            t => t != null && t.Name == "InventoryController");
                    }
                    catch { }

                    if (ggaInventoryType != null) break;
                }

                MethodInfo ggaUpdate = ggaInventoryType?.GetMethod(
                    "Update",
                    BindingFlags.Instance | BindingFlags.Public |
                    BindingFlags.NonPublic);

                MethodInfo ggaPostfix = typeof(GrannyGetsAngry).GetMethod(
                    "GgaInventoryUpdatePostfix",
                    BindingFlags.Static | BindingFlags.NonPublic);

                if (ggaUpdate != null && ggaPostfix != null)
                {
                    _harmony.Patch(ggaUpdate, postfix: new HarmonyMethod(ggaPostfix));
                    LoggerInstance.Msg("[GGA] INVENTORY UPDATE DROP MONITOR PATCH OK: " +
                        ggaInventoryType.FullName + "::Update");
                }
                else
                {
                    LoggerInstance.Error("[GGA] InventoryController.Update or postfix not found.");
                }
            }
            catch (Exception ggaPatchEx)
            {
                LoggerInstance.Error("[GGA] Inventory monitor patch failed: " + ggaPatchEx);
            }
            if (dropPatches == 0)
                LoggerInstance.Error("[GGA] NO DROP HOOKS FOUND.");
            if (grannyPatches == 0)
                LoggerInstance.Warning("[GGA] Granny Update hook not found.");
        }
        catch (Exception ex)
        {
            LoggerInstance.Error("[GGA] Initialization exception: " + ex);
        }
    }

    private static void DropPostfix(MethodBase __originalMethod)
    {
        try
        {
            Instance?.OnDropDetected(__originalMethod);
        }
        catch (Exception ex)
        {
            Instance?.LoggerInstance.Error("[GGA] Drop postfix error: " + ex);
        }
    }

    private static void PickupUpdatePostfix(object __instance, MethodBase __originalMethod)
    {
        try
        {
            Instance?.CheckPickupDropState(__instance);
        }
        catch (Exception ex)
        {
            Instance?.LoggerInstance.Warning("[GGA] Pickup state check error: " + ex.Message);
        }
    }

    private void CheckPickupDropState(object instance)
    {
        if (instance == null) return;

        Type type = instance.GetType();
        const BindingFlags flags = BindingFlags.Instance |
            BindingFlags.Public | BindingFlags.NonPublic;

        bool? dropped = null;

        PropertyInfo property = type.GetProperty("dropObject", flags);
        if (property != null && property.PropertyType == typeof(bool))
            dropped = (bool)property.GetValue(instance);

        if (!dropped.HasValue)
        {
            FieldInfo field = type.GetField("dropObject", flags);
            if (field != null && field.FieldType == typeof(bool))
                dropped = (bool)field.GetValue(instance);
        }

        if (!dropped.HasValue) return;

        if (!dropped.Value)
        {
            _lastPickupDropState = false;
            return;
        }

        if (!_lastPickupDropState)
        {
            _lastPickupDropState = true;
            LoggerInstance.Msg("[GGA] PickUp.dropObject changed to true.");
            OnDropDetected(null);
        }
    }

    private static void GrannyUpdatePostfix(object __instance)
    {
        try
        {
            Instance?.OnGrannyUpdate(__instance);
        }
        catch (Exception ex)
        {
            Instance?.LoggerInstance.Error("[GGA] Granny update error: " + ex);
        }
    }

    private static GrannyGetsAngry Instance;

    public override void OnLateInitializeMelon()
    {
        Instance = this;
    }

    private void OnDropDetected(MethodBase method)
    {
        LoggerInstance.Msg("[GGA] DROP EVENT: " + (method == null ? "PickUp.dropObject" : method.DeclaringType.FullName + "::" + method.Name));

        if (_active)
        {
            _expiresAt = Time.time + Duration;
            LoggerInstance.Msg("[GGA] Boost duration refreshed.");
            return;
        }

        _pending = true;
        _pendingWarned = false;
        _pendingUntil = Time.time + 3f;
        TryStartBoost();
    }

    private void OnGrannyUpdate(object instance)
    {
        if (instance == null) return;

        if (_granny == null)
        {
            _granny = instance;
            LoggerInstance.Msg("[GGA] Granny instance acquired from Update: " +
                instance.GetType().FullName);
        }

        if (_pending && !_active)
            TryStartBoost();
    }

    public override void OnUpdate()
    {
        if (_pending && !_active)
        {
            TryStartBoost();

            if (_pending && Time.time > _pendingUntil && !_pendingWarned)
            {
                _pendingWarned = true;
                LoggerInstance.Warning("[GGA] Granny not found after drop event.");
            }
        }

        if (!_active) return;

        if (Time.time >= _expiresAt)
        {
            EndBoost();
            return;
        }

        ApplyBoostValues();
    }

    private void TryStartBoost()
    {
        if (!_pending) return;

        if (_granny == null)
            _granny = FindGranny();

        if (_granny == null)
            return;

        _pending = false;
        _active = true;
        _expiresAt = Time.time + Duration;

        CaptureSpeedValues();
        CaptureEyeMaterials();

        LoggerInstance.Msg("[GGA] BOOST STARTED: x" + Multiplier +
            " for " + Duration + " seconds.");

        ApplyBoostValues();
    }

    private object FindGranny()
    {
        try
        {
            MonoBehaviour[] components =
                UnityEngine.Object.FindObjectsOfType<MonoBehaviour>();

            LoggerInstance.Msg("[GGA] Active MonoBehaviours scanned: " +
                (components == null ? 0 : components.Length));

            if (components == null) return null;

            foreach (MonoBehaviour component in components)
            {
                if (component == null) continue;

                Type type = component.GetType();
                if (type.Name != "EnemyAIGranny") continue;

                LoggerInstance.Msg("[GGA] Granny component found: " +
                    type.FullName + " | object=" + component.name);

                return component;
            }
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning("[GGA] Granny search error: " + ex);
        }

        LoggerInstance.Warning("[GGA] EnemyAIGranny instance not found in active components.");
        return null;
    }
    private static Type FindType(string shortName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                Type found = assembly.GetTypes().FirstOrDefault(
                    t => t != null && t.Name == shortName);
                if (found != null) return found;
            }
            catch (ReflectionTypeLoadException e)
            {
                Type found = e.Types.FirstOrDefault(
                    t => t != null && t.Name == shortName);
                if (found != null) return found;
            }
            catch { }
        }
        return null;
    }

    private static GameObject GetGameObject(object obj)
    {
        try
        {
            PropertyInfo p = obj.GetType().GetProperty(
                "gameObject",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            return p == null ? null : p.GetValue(obj) as GameObject;
        }
        catch { return null; }
    }

    private void CaptureSpeedValues()
    {
        _speedMembers.Clear();
        _originalSpeeds.Clear();

        Type type = _granny.GetType();

        foreach (string name in SpeedNames)
        {
            PropertyInfo p = type.GetProperty(
                name, BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic);

            if (p != null && p.CanRead && p.CanWrite &&
                p.GetIndexParameters().Length == 0 &&
                p.PropertyType == typeof(float))
            {
                try
                {
                    float value = (float)p.GetValue(_granny);
                    _speedMembers.Add(p);
                    _originalSpeeds[p] = value;
                    LoggerInstance.Msg("[GGA] Speed property captured: " +
                        name + " = " + value);
                    continue;
                }
                catch { }
            }

            FieldInfo f = type.GetField(
                name, BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic);

            if (f != null && f.FieldType == typeof(float))
            {
                try
                {
                    float value = (float)f.GetValue(_granny);
                    _speedMembers.Add(f);
                    _originalSpeeds[f] = value;
                    LoggerInstance.Msg("[GGA] Speed field captured: " +
                        name + " = " + value);
                }
                catch { }
            }
        }

        LoggerInstance.Msg("[GGA] Speed members captured: " +
            _speedMembers.Count);

        if (_speedMembers.Count == 0)
            LoggerInstance.Warning("[GGA] No writable speed members found.");
    }

    private void ApplyBoostValues()
    {
        foreach (MemberInfo member in _speedMembers)
        {
            if (!_originalSpeeds.ContainsKey(member)) continue;

            try
            {
                SetMemberValue(member, _originalSpeeds[member] * Multiplier);
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning("[GGA] Speed write failed: " +
                    member.Name + " | " + ex.Message);
            }
        }

        foreach (EyeSnapshot snapshot in _eyeSnapshots)
        {
            try
            {
                if (snapshot.Material == null) continue;
                if (snapshot.HasColor)
                    snapshot.Material.SetColor("_Color", Color.red);
                if (snapshot.HasEmission)
                    snapshot.Material.SetColor("_EmissionColor", Color.red);
            }
            catch { }
        }
    }

    private void SetMemberValue(MemberInfo member, float value)
    {
        PropertyInfo p = member as PropertyInfo;
        if (p != null)
        {
            p.SetValue(_granny, value);
            return;
        }

        FieldInfo f = member as FieldInfo;
        if (f != null)
            f.SetValue(_granny, value);
    }

    private void CaptureEyeMaterials()
    {
        _eyeSnapshots.Clear();
        _savedMaterials.Clear();

        GameObject root = GetGameObject(_granny);
        if (root == null)
        {
            LoggerInstance.Warning("[GGA] Granny GameObject unavailable.");
            return;
        }

        try
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);

            foreach (Renderer renderer in renderers)
            {
                if (renderer == null) continue;

                string path = GetPath(renderer.transform, root.transform);
                var materials = renderer.materials;
                bool rendererIsEye =
                    path.IndexOf("eye", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    renderer.name.IndexOf("eye", StringComparison.OrdinalIgnoreCase) >= 0;

                foreach (Material material in materials)
                {
                    if (material == null) continue;

                    bool materialIsEye =
                        material.name.IndexOf("eye", StringComparison.OrdinalIgnoreCase) >= 0;

                    LoggerInstance.Msg("[GGA] Renderer scan: " + path +
                        " | material=" + material.name);

                    if (!rendererIsEye && !materialIsEye)
                        continue;

                    int id = material.GetInstanceID();
                    if (!_savedMaterials.Add(id))
                        continue;

                    EyeSnapshot snap = new EyeSnapshot();
                    snap.Material = material;
                    snap.HasColor = material.HasProperty("_Color");
                    snap.HasEmission = material.HasProperty("_EmissionColor");

                    if (snap.HasColor)
                        snap.Color = material.GetColor("_Color");
                    if (snap.HasEmission)
                        snap.Emission = material.GetColor("_EmissionColor");

                    _eyeSnapshots.Add(snap);
                    LoggerInstance.Msg("[GGA] EYE MATERIAL FOUND: " +
                        path + " | " + material.name);
                }
            }
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning("[GGA] Eye scan failed: " + ex);
        }

        LoggerInstance.Msg("[GGA] Eye materials captured: " +
            _eyeSnapshots.Count);

        if (_eyeSnapshots.Count == 0)
            LoggerInstance.Warning("[GGA] No eye-named renderer/material found.");
    }

    private static string GetPath(Transform t, Transform root)
    {
        string path = t.name;
        Transform parent = t.parent;
        int guard = 0;

        while (parent != null && parent != root && guard++ < 40)
        {
            path = parent.name + "/" + path;
            parent = parent.parent;
        }

        return path;
    }

    private void EndBoost()
    {
        foreach (MemberInfo member in _speedMembers)
        {
            if (!_originalSpeeds.ContainsKey(member)) continue;

            try { SetMemberValue(member, _originalSpeeds[member]); }
            catch { }
        }

        foreach (EyeSnapshot snapshot in _eyeSnapshots)
        {
            try
            {
                if (snapshot.Material == null) continue;
                if (snapshot.HasColor)
                    snapshot.Material.SetColor("_Color", snapshot.Color);
                if (snapshot.HasEmission)
                    snapshot.Material.SetColor("_EmissionColor", snapshot.Emission);
            }
            catch { }
        }

        _active = false;
        _pending = false;

        LoggerInstance.Msg("[GGA] BOOST ENDED: speed and eye colors restored.");

        _speedMembers.Clear();
        _originalSpeeds.Clear();
        _eyeSnapshots.Clear();
        _savedMaterials.Clear();
    }
    // GGA INVENTORY DROP MONITOR IMPLEMENTATION
    private sealed class GgaDropState
    {
        public int TransformId;
        public int ParentId;
        public bool? IsKinematic;
        public float Velocity;
        public bool Initialized;
    }

    private static readonly Dictionary<int, GgaDropState> GgaDropStates =
        new Dictionary<int, GgaDropState>();

    private static object GgaReadMember(object obj, string name)
    {
        if (obj == null) return null;

        try
        {
            Type type = obj.GetType();
            BindingFlags flags = BindingFlags.Instance |
                BindingFlags.Public | BindingFlags.NonPublic;

            PropertyInfo property = type.GetProperty(name, flags);
            if (property != null && property.GetIndexParameters().Length == 0)
                return property.GetValue(obj, null);

            FieldInfo field = type.GetField(name, flags);
            if (field != null)
                return field.GetValue(obj);
        }
        catch { }

        return null;
    }

    private static int GgaObjectId(object obj)
    {
        if (obj == null) return 0;

        try
        {
            MethodInfo method = obj.GetType().GetMethod(
                "GetInstanceID",
                BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic);

            if (method != null)
                return Convert.ToInt32(method.Invoke(obj, null));
        }
        catch { }

        return obj.GetHashCode();
    }

    private static float GgaVelocityMagnitude(object rigidbody)
    {
        object velocity = GgaReadMember(rigidbody, "linearVelocity");
        if (velocity == null)
            velocity = GgaReadMember(rigidbody, "velocity");

        if (velocity == null) return 0f;

        try
        {
            float x = Convert.ToSingle(GgaReadMember(velocity, "x"));
            float y = Convert.ToSingle(GgaReadMember(velocity, "y"));
            float z = Convert.ToSingle(GgaReadMember(velocity, "z"));

            return (float)Math.Sqrt(x * x + y * y + z * z);
        }
        catch { return 0f; }
    }

    private static void GgaInventoryUpdatePostfix(
        object __instance,
        MethodBase __originalMethod)
    {
        try
        {
            if (__instance == null) return;

            int controllerId = GgaObjectId(__instance);
            if (controllerId == 0) return;

            object droppedTransform = GgaReadMember(__instance, "dropObject");
            object rigidbody = GgaReadMember(__instance, "objectRB");

            int transformId = GgaObjectId(droppedTransform);
            object parent = GgaReadMember(droppedTransform, "parent");
            int parentId = GgaObjectId(parent);

            bool? isKinematic = null;
            object rawKinematic = GgaReadMember(rigidbody, "isKinematic");

            if (rawKinematic != null)
            {
                try { isKinematic = Convert.ToBoolean(rawKinematic); }
                catch { }
            }

            float velocity = GgaVelocityMagnitude(rigidbody);

            GgaDropState state;
            if (!GgaDropStates.TryGetValue(controllerId, out state))
            {
                state = new GgaDropState();
                GgaDropStates[controllerId] = state;
            }

            if (!state.Initialized)
            {
                state.TransformId = transformId;
                state.ParentId = parentId;
                state.IsKinematic = isKinematic;
                state.Velocity = velocity;
                state.Initialized = true;

                Instance?.LoggerInstance.Msg(
                    "[GGA] Inventory monitor active | controller=" + controllerId +
                    " | dropObject=" + transformId +
                    " | parent=" + parentId +
                    " | kinematic=" + isKinematic +
                    " | velocity=" + velocity);

                return;
            }

            bool dropped = false;
            string reason = "";

            if (state.TransformId != 0 && transformId == 0)
            {
                dropped = true;
                reason = "dropObject became null";
            }
            else if (state.TransformId != 0 &&
                     transformId != 0 &&
                     state.TransformId != transformId &&
                     state.ParentId != 0)
            {
                dropped = true;
                reason = "held transform changed";
            }
            else if (state.ParentId != 0 && parentId == 0)
            {
                dropped = true;
                reason = "transform detached from parent";
            }
            else if (state.IsKinematic == true && isKinematic == false)
            {
                dropped = true;
                reason = "Rigidbody isKinematic true -> false";
            }
            else if (transformId != 0 && parentId == 0 &&
                     state.Velocity < 0.15f && velocity > 0.6f)
            {
                dropped = true;
                reason = "Rigidbody started moving";
            }

            state.TransformId = transformId;
            state.ParentId = parentId;
            state.IsKinematic = isKinematic;
            state.Velocity = velocity;

            if (dropped)
            {
                Instance?.LoggerInstance.Msg(
                    "[GGA] DROP DETECTED by InventoryController: " + reason);

                Instance?.OnDropDetected(__originalMethod);
            }
        }
        catch (Exception ex)
        {
            Instance?.LoggerInstance.Error(
                "[GGA] Inventory drop monitor exception: " + ex);
        }
    }
}




