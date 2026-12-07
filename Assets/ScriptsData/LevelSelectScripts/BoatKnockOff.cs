using System.Collections;
using UnityEngine;

/// <summary>
/// The soul knocked off the level select boat — the player's loss and reset.
///
/// Any bump with the boat going at or above the Boat Control preset's Knock Off Speed rolls the
/// Knock Off Chance. Lose the roll and:
///
///   1. the soul fish comes off the top of the mast and arcs off the boat, away from what was hit;
///   2. it sinks; the camera follows it down to the water and holds there, above the surface, as
///      the soul's light goes out;
///   3. fade to black; fade in on the angel diving into the water and grabbing it;
///   4. fade to black; fade in on her carrying it back down onto the boat, which has stopped
///      where it was; the soul goes back on the mast, its light comes on, she flies off and the
///      boat is handed back.
///
/// A STAND-IN for the sequence (2026-12-06): the timings and distances are constants here, not
/// settings, and the angel is simply moved along straight lines playing her flying animation.
/// The boat is reset where it stopped; where a reset puts it is still to be designed.
///
/// Added to the boat at play by <see cref="LevelSelectBoatControl"/>, so it needs no wiring.
/// </summary>
[DisallowMultipleComponent]
public class BoatKnockOff : MonoBehaviour
{
    // ── Stand-in timings and distances (seconds; distances in boat lengths) ──
    const float RollCooldown = 0.5f;   // one roll per bump, not one per frame of a scrape
    const float ArcTime      = 0.7f;
    const float ArcHeight    = 0.8f;
    const float ArcAway      = 1.3f;
    const float SinkTime     = 2f;     // the light goes out over the sink
    const float SinkDepth    = 1f;
    const float DarkHold     = 0.4f;   // still, light out, before the first fade
    const float FadeTime     = 0.6f;
    const float BlackHold    = 0.3f;
    const float DiveTime     = 1.2f;
    const float ClimbTime    = 0.9f;
    const float CarryTime    = 1.8f;
    const float AngelHeight  = 6f;     // the least she starts a dive or a carry above the water
    const float LightBack    = 1f;     // the soul's light (and the boat light) coming back on, once home

    LevelSelectBoatControl      _control;
    LevelSelectCameraController _camera;
    BoatDesignModel             _model;
    Transform                   _camPoint;

    // The soul fish while it is off the boat.
    Transform _fish;
    Transform _fishHome;     // the part it hangs from on the boat (the Shoulder)
    Vector3   _headInFish;   // the middle of its head, in its own space

    AngelCompanion _angel;
    bool  _angelFlying;
    float _nextRoll;
    bool  _running;
    float _black;            // 0..1, how far the screen is faded to black

    /// <summary>True from the soul being knocked off until the boat is handed back.</summary>
    public bool IsRunning => _running;

    /// <summary>Handed the boat control by the control itself, when it adds this to the boat.</summary>
    public void Wire(LevelSelectBoatControl control) => _control = control;

    void Awake()
    {
        if (_control == null) _control = FindFirstObjectByType<LevelSelectBoatControl>();
    }

    // ── The bump ──

    void OnCollisionEnter(Collision collision)
    {
        if (_running || _control == null || Time.time < _nextRoll) return;
        if (_control.IntroMode || _control.ControlsFrozen || PauseManager.IsPaused) return;

        var   tune  = _control.Settings;
        float speed = _control.CurrentSpeed;
        if (speed < tune.knockOffSpeed) return;

        _nextRoll = Time.time + RollCooldown;
        float roll    = Random.value * 100f;
        bool  knocked = roll < tune.knockOffChance;

        Debug.Log($"[KnockOff] bump '{collision.collider.name}' speed={speed:F2} (needs {tune.knockOffSpeed:F2}) " +
                  $"roll={roll:F0} chance={tune.knockOffChance:F0}% → {(knocked ? "KNOCKED OFF" : "stays on")}", this);
        if (!knocked) return;

        Vector3 away = collision.contactCount > 0 ? collision.GetContact(0).normal : -transform.forward;
        StartCoroutine(Run(away));
    }

    // ── The sequence ──

    IEnumerator Run(Vector3 away)
    {
        _model = GetComponentInChildren<BoatDesignModel>();
        _fish  = _model != null ? _model.PartTransform(BoatDesignBuilder.Part.SoulFish) : null;
        if (_fish == null || _fish.parent == null)
        {
            Debug.LogWarning("[KnockOff] No soul fish on the boat (is the boat design's Top the Soul Fish?) — nothing to knock off.", this);
            yield break;
        }

        _running = true;
        _control.ControlsFrozen = true;

        float   length = BoatLength();
        float   waterY = _control.BoatTransform.position.y;
        Vector3 head   = _model.InstLightPosition;

        // Off the mast and into the world, keeping where it is.
        _fishHome   = _fish.parent;
        _headInFish = _fish.InverseTransformPoint(head);
        _fish.SetParent(null, true);
        _model.SoulOnBoat     = false;
        _model.SoulLightShare = 1f;

        _camera = FindFirstObjectByType<LevelSelectCameraController>();
        if (_camPoint == null) _camPoint = new GameObject("KnockOffCameraPoint").transform;
        _camPoint.position = head;
        if (_camera != null) _camera.FollowOverride = _camPoint;

        // 1. The arc, off the boat away from what it hit.
        Vector3 flat = new Vector3(away.x, 0f, away.z);
        if (flat.sqrMagnitude < 1e-6f) flat = -_control.BoatTransform.forward;
        flat.Normalize();

        Vector3 landing = head + flat * (ArcAway * length);
        float   landY   = _control.TrySampleSurface(landing, out float sampled) ? sampled : waterY;
        landing.y = landY;

        for (float t = 0f; t < 1f; )
        {
            t = Mathf.Min(1f, t + Time.deltaTime / ArcTime);
            Vector3 p = Vector3.Lerp(head, landing, t);
            p.y += 4f * ArcHeight * length * t * (1f - t);
            PutHead(p);
            yield return null;
        }

        // 2. The sink. The camera stays above the water, over where it went in.
        Vector3 under = landing + Vector3.down * (SinkDepth * length);
        for (float t = 0f; t < 1f; )
        {
            t = Mathf.Min(1f, t + Time.deltaTime / SinkTime);
            PutHead(Vector3.Lerp(landing, under, Mathf.SmoothStep(0f, 1f, t)));
            _model.SoulLightShare = 1f - t;
            yield return null;
        }
        _model.SoulLightShare = 0f;
        yield return Wait(DarkHold);

        // 3. The angel dives in and grabs it.
        yield return Fade(1f);
        _angel       = FindFirstObjectByType<AngelCompanion>();
        _angelFlying = _angel != null && _angel.BeginScriptedFlight();
        if (!_angelFlying)
            Debug.LogWarning("[KnockOff] No angel free to fly the rescue — the soul is simply put back.", this);

        if (_angelFlying)
        {
            float   height = Mathf.Max(AngelHeight * length, _angel.transform.position.y - landY);
            Vector3 above  = landing + Vector3.up * height;
            _angel.ScriptedPlace(above, -flat);
            yield return Wait(BlackHold);
            yield return Fade(0f);

            // The dive: gathering speed all the way down, into the water to the soul.
            for (float t = 0f; t < 1f; )
            {
                t = Mathf.Min(1f, t + Time.deltaTime / DiveTime);
                _angel.ScriptedMoveTo(Vector3.Lerp(above, under, t * t), Time.deltaTime);
                yield return null;
            }

            // Grabbed: it goes where she goes, and she climbs back out of the water.
            Vector3 climbTo = landing + Vector3.up * (height * 0.5f);
            StartCoroutine(Fade(1f, ClimbTime - FadeTime));
            for (float t = 0f; t < 1f; )
            {
                t = Mathf.Min(1f, t + Time.deltaTime / ClimbTime);
                _angel.ScriptedMoveTo(Vector3.Lerp(under, climbTo, Mathf.SmoothStep(0f, 1f, t)), Time.deltaTime);
                PutHead(_angel.transform.position);
                yield return null;
            }
            while (_black < 1f) yield return null;
        }

        // 4. The reset: back to the boat, where it stopped.
        if (_camera != null) _camera.FollowOverride = null;
        Vector3 homeHead = _fishHome.TransformPoint(_headInFish);

        if (_angelFlying)
        {
            Transform boat   = _control.BoatTransform;
            float     height = Mathf.Max(AngelHeight * length, 1f);
            // From ahead of the boat, so she comes toward the camera behind it rather than past it.
            Vector3   from   = homeHead + Vector3.up * height + boat.forward * (height * 0.5f);
            _angel.ScriptedPlace(from, homeHead - from);
            PutHead(from);
            yield return Wait(BlackHold);
            yield return Fade(0f);

            // Carried down onto the mast, slowing as she sets it down.
            Quaternion turnFrom = _fish.rotation;
            for (float t = 0f; t < 1f; )
            {
                t = Mathf.Min(1f, t + Time.deltaTime / CarryTime);
                float e = 1f - (1f - t) * (1f - t);
                homeHead = _fishHome.TransformPoint(_headInFish);
                _angel.ScriptedMoveTo(Vector3.Lerp(from, homeHead, e), Time.deltaTime);
                _fish.rotation = Quaternion.Slerp(turnFrom, _fishHome.rotation, e);
                PutHead(_angel.transform.position);
                yield return null;
            }
        }
        else
        {
            yield return Wait(BlackHold);
        }

        Finish(lightOn: false);
        StartCoroutine(LightBackOn());
        if (!_angelFlying) yield return Fade(0f);
        Debug.Log("[KnockOff] soul back on the boat — handed back to the player.", this);
    }

    /// <summary>The soul's light, out since it sank, fading back on now it is home — the boat light
    /// (centred on the soul) comes back with it. Gives way to a fresh knock-off.</summary>
    IEnumerator LightBackOn()
    {
        for (float t = 0f; t < 1f; )
        {
            if (_running || _model == null) yield break;
            t = Mathf.Min(1f, t + Time.deltaTime / LightBack);
            _model.SoulLightShare = t;
            yield return null;
        }
    }

    /// <summary>Puts the soul fish back on the mast and hands everything back. The soul's light
    /// is put straight back on unless <paramref name="lightOn"/> is false (it then fades in).</summary>
    void Finish(bool lightOn = true)
    {
        if (_fish != null && _fishHome != null)
        {
            _fish.SetParent(_fishHome, false);
            _fish.localPosition = Vector3.zero;
            _fish.localRotation = Quaternion.identity;
            _fish.localScale    = Vector3.one;
        }
        if (_model != null)
        {
            _model.SoulOnBoat = true;
            if (lightOn) _model.SoulLightShare = 1f;
        }
        if (_angelFlying && _angel != null) _angel.EndScriptedFlight();
        _angelFlying = false;
        if (_camera != null) _camera.FollowOverride = null;
        if (_control != null) _control.ControlsFrozen = false;
        _running = false;
    }

    void OnDisable()
    {
        StopAllCoroutines();
        if (_model != null) _model.SoulLightShare = 1f;   // a fade-in cut short
        if (!_running) return;
        Finish();
        _black = 0f;
    }

    void OnDestroy()
    {
        if (_camPoint != null) Destroy(_camPoint.gameObject);
    }

    // ── Helpers ──

    /// <summary>Moves the soul fish so the middle of its head is at <paramref name="head"/>.</summary>
    void PutHead(Vector3 head)
    {
        _fish.position += head - _fish.TransformPoint(_headInFish);

        // The camera follows it, but never below the water: it holds at the surface as it sinks.
        if (_camPoint != null && _camera != null && _camera.FollowOverride == _camPoint)
            _camPoint.position = new Vector3(head.x, Mathf.Max(head.y, WaterAt(head)), head.z);
    }

    // The water under a point — the camera point never follows the soul below it.
    float WaterAt(Vector3 at) =>
        _control.TrySampleSurface(at, out float y) ? y : _control.BoatTransform.position.y;

    /// <summary>The hull's length — the stand-in's distances are measured in it.</summary>
    float BoatLength()
    {
        var hull = _model.PartTransform(BoatDesignBuilder.Part.Hull);
        if (hull != null && hull.TryGetComponent<Renderer>(out var r))
        {
            Vector3 size = r.bounds.size;
            float   flat = Mathf.Max(size.x, size.z);
            if (flat > 0.001f) return flat;
        }
        return 0.5f;
    }

    static IEnumerator Wait(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
    }

    IEnumerator Fade(float to, float delay = 0f)
    {
        if (delay > 0f) yield return Wait(delay);
        float from = _black;
        for (float t = 0f; t < 1f; )
        {
            t = Mathf.Min(1f, t + Time.deltaTime / FadeTime);
            _black = Mathf.Lerp(from, to, t);
            yield return null;
        }
        _black = to;
    }

    void OnGUI()
    {
        if (_black <= 0f) return;
        GUI.depth = -1000;
        Color was = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, _black);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = was;
    }
}
