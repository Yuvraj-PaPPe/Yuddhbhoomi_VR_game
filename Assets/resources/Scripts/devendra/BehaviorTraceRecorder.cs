using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Real deterministic behavior trace recorder.
/// Updates only on discrete events (successful card deployments), not per-frame.
/// No deltaTime usage, no randomness.
/// </summary>
public class BehaviorTraceRecorder : MonoBehaviour, IBehaviorTraceSource
{
    public static BehaviorTraceRecorder Instance { get; private set; }

    [Header("Identity")]
    [SerializeField] private string traceId = "trace_local";

    [Header("Normalization")]
    [SerializeField] private float maxExpectedCardCost = 10f; // normalize cost to 0..1 (10 because max energy/cost is 10)
    [Range(0f, 1f)] [SerializeField] private float highCostThreshold01 = 0.75f;
    [Range(0f, 1f)] [SerializeField] private float lowCostThreshold01 = 0.35f;

    private int _plays;
    private float _sumCost01;
    private float _sumCostSq01;
    private int _highCostPlays;
    private int _lowCostPlays;

    private readonly HashSet<string> _uniqueCards = new HashSet<string>();
    private BehaviorTrace _current;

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

    public string GetTraceId() => traceId;
    public BehaviorTrace GetCurrentTrace() => _current;

    /// <summary>
    /// Call ONLY after a successful deploy (energy actually spent).
    /// </summary>
    public void RecordSuccessfulDeploy(UnitData card)
    {
        if (card == null) return;

        float cost01 = Mathf.Clamp01(card.cost / Mathf.Max(0.0001f, maxExpectedCardCost));

        _plays++;
        _sumCost01 += cost01;
        _sumCostSq01 += cost01 * cost01;

        if (cost01 >= highCostThreshold01) _highCostPlays++;
        if (cost01 <= lowCostThreshold01) _lowCostPlays++;

        _uniqueCards.Add(card.unitName);

        RecomputeTrace();
    }

    public void ResetTrace(string newTraceId = null)
    {
        if (!string.IsNullOrEmpty(newTraceId))
            traceId = newTraceId;

        _plays = 0;
        _sumCost01 = 0f;
        _sumCostSq01 = 0f;
        _highCostPlays = 0;
        _lowCostPlays = 0;
        _uniqueCards.Clear();
        _current = default;
    }

    private void RecomputeTrace()
    {
        if (_plays <= 0)
        {
            _current = default;
            return;
        }

        float avgCost01 = _sumCost01 / _plays;

        float ex2 = _sumCostSq01 / _plays;
        float variance = Mathf.Max(0f, ex2 - (avgCost01 * avgCost01));
        float std = Mathf.Sqrt(variance);

        // Lower std => higher consistency
        float consistency01 = Mathf.Clamp01(1f - (std / 0.5f));

        float highCostRatio = (float)_highCostPlays / _plays;
        float lowCostRatio = (float)_lowCostPlays / _plays;

        float adaptability01 = Mathf.Clamp01((float)_uniqueCards.Count / _plays);

        _current = new BehaviorTrace
        {
            aggression = Quantize01(avgCost01),
            risk_taking = Quantize01(highCostRatio),
            patience = Quantize01(lowCostRatio),
            consistency = Quantize01(consistency01),
            adaptability = Quantize01(adaptability01),
            foresight = Quantize01(Mathf.Clamp01((1f - Mathf.Abs(avgCost01 - 0.5f) * 2f) * (1f - highCostRatio)))
        };
    }

    private static float Quantize01(float v)
    {
        v = Mathf.Clamp01(v);
        return Mathf.Round(v * 1000f) / 1000f;
    }
}