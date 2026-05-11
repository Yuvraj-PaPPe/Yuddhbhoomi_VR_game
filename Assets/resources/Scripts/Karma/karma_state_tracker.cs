using UnityEngine;
using System.Reflection;

/// <summary>
/// Deterministic Behavior -> Karma -> Explanation bridge.
/// No event-based karma scoring.
/// Card play / turn end is ONLY a trigger to recompute from behavior_trace (or mock fallback).
/// </summary>
public class KarmaStateTracker : MonoBehaviour
{
    public static KarmaStateTracker Instance { get; private set; }

    [Header("Behavior Trace Source (if available). If missing, uses deterministic mock fallback below.")]
    [SerializeField] private MonoBehaviour behaviorTraceSource;

    [Header("Mock fallback (used when behaviorTraceSource is null or invalid)")]
    [SerializeField] private SampleScenario sampleScenario = SampleScenario.Aggressive;

    public enum SampleScenario
    {
        Aggressive,
        Defensive,
        Mixed
    }

    private int _turnId = 0;

    private KarmaDerivationEngine.KarmaOutput _lastOutput;
    private bool _hasOutput;
    private string _lastOutputJson;

    public bool HasOutput => _hasOutput;
    public string LastOutputJson => _lastOutputJson;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    /// <summary>
    /// COMPATIBILITY: Some systems (ex: GameManagerVR) call this.
    /// This resets only the derivation/output state (explanation layer).
    /// </summary>
    public void ResetMatchKarma()
    {
        ResetForNewMatch();
    }

    /// <summary>
    /// Preferred reset name for the new system.
    /// </summary>
    public void ResetForNewMatch()
    {
        _turnId = 0;
        _hasOutput = false;
        _lastOutputJson = null;
        _lastOutput = default;

        Debug.Log("[KARMA] ResetForNewMatch completed.");
    }

    /// <summary>
    /// Call this on card play / turn end to recompute karma.
    /// This does NOT use card data for karma; it only triggers recompute from behavior_trace.
    /// </summary>
    public void TriggerDerivation()
    {
        _turnId += 1;

        // 1) Get trace_id
        string traceId = TryInvokeString(behaviorTraceSource, "GetTraceId")
            ?? ("mock_" + sampleScenario.ToString().ToLowerInvariant());

        // 2) Get behavior_trace (prefer GetCurrentTrace, fallback GetFinalTrace)
        bool gotTrace = TryInvokeBehaviorTrace(behaviorTraceSource, "GetCurrentTrace", out BehaviorTrace trace) ||
                        TryInvokeBehaviorTrace(behaviorTraceSource, "GetFinalTrace", out trace);

        if (!gotTrace)
        {
            trace = GetSampleTrace(sampleScenario);
        }

        // 3) Derive karma deterministically
        _lastOutput = KarmaDerivationEngine.Derive(traceId, _turnId, trace);
        _hasOutput = true;

        // 4) Proof logs (input + output)
        Debug.Log("[BEHAVIOR_TRACE] " + JsonUtility.ToJson(trace));

        _lastOutputJson = JsonUtility.ToJson(_lastOutput, true);
        Debug.Log("[KARMA_JSON]\n" + _lastOutputJson);

        Debug.Log(
            $"[KARMA_OUTPUT] trace_id={_lastOutput.trace_id} turn_id={_lastOutput.turn_id} " +
            $"pattern={_lastOutput.karma.pattern} intensity={_lastOutput.karma.intensity:F2} " +
            $"direction={_lastOutput.karma.direction} explanation={_lastOutput.karma.explanation}"
        );
    }

    /// <summary>
    /// Backward-compatible alias for older call sites (e.g., ResultUIManager).
    /// </summary>
    public void RecomputeFromBehaviorTrace()
    {
        TriggerDerivation();
    }

    public bool TryGetLastKarmaOutput(out KarmaDerivationEngine.KarmaOutput output)
    {
        output = _lastOutput;
        return _hasOutput;
    }

    // Optional legacy helper if some UI expects a single string.
    public string GetFinalKarmaState()
    {
        if (!_hasOutput) return "Unknown";
        return _lastOutput.karma.pattern;
    }

    // -------------------------
    // Deterministic mock traces
    // -------------------------
    private static BehaviorTrace GetSampleTrace(SampleScenario s)
    {
        switch (s)
        {
            case SampleScenario.Aggressive:
                return new BehaviorTrace
                {
                    aggression = 0.90f,
                    risk_taking = 0.85f,
                    patience = 0.20f,
                    consistency = 0.30f,
                    adaptability = 0.55f,
                    foresight = 0.30f
                };

            case SampleScenario.Defensive:
                return new BehaviorTrace
                {
                    aggression = 0.25f,
                    risk_taking = 0.20f,
                    patience = 0.85f,
                    consistency = 0.80f,
                    adaptability = 0.70f,
                    foresight = 0.75f
                };

            default: // Mixed
                return new BehaviorTrace
                {
                    aggression = 0.55f,
                    risk_taking = 0.45f,
                    patience = 0.55f,
                    consistency = 0.50f,
                    adaptability = 0.50f,
                    foresight = 0.55f
                };
        }
    }

    // -------------------------
    // Reflection helpers (provider-agnostic)
    // -------------------------
    private static string TryInvokeString(MonoBehaviour source, string methodName)
    {
        if (source == null) return null;

        MethodInfo mi = source.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (mi == null) return null;
        if (mi.ReturnType != typeof(string)) return null;

        return mi.Invoke(source, null) as string;
    }

    private static bool TryInvokeBehaviorTrace(MonoBehaviour source, string methodName, out BehaviorTrace trace)
    {
        trace = default;

        if (source == null) return false;

        MethodInfo mi = source.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (mi == null) return false;
        if (mi.ReturnType != typeof(BehaviorTrace)) return false;

        object result = mi.Invoke(source, null);
        if (result is BehaviorTrace bt)
        {
            trace = bt;
            return true;
        }

        return false;
    }
}