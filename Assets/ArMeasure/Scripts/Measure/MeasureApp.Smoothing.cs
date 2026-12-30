using System;
using UnityEngine;

public partial class MeasureApp
{
    const int SmoothWindowSize = 6;
    const float OutlierJumpMeters = 0.09f;
    const int OutlierConfirmFrames = 2;
    const int SmoothMissResetFrames = 4;

    struct SmoothSample
    {
        public Vector3 position;
        public Quaternion rotation;
    }

    readonly SmoothSample[] smoothSamples = new SmoothSample[SmoothWindowSize];
    readonly float[] medianScratch = new float[SmoothWindowSize];
    int smoothCount;
    int smoothHead;
    int smoothMissFrames;

    int outlierCandidateCount;
    Vector3 outlierCandidatePos;
    Quaternion outlierCandidateRot = Quaternion.identity;

    void ResetRaycastSmoother()
    {
        smoothCount = 0;
        smoothHead = 0;
        smoothMissFrames = 0;
        outlierCandidateCount = 0;
    }

    void NotifyRaycastMiss()
    {
        smoothMissFrames++;
        if (smoothMissFrames >= SmoothMissResetFrames)
            ResetRaycastSmoother();
    }

    void FilterRaycastHit(Vector3 rawPos, Quaternion rawRot, out Vector3 filteredPos, out Quaternion filteredRot)
    {
        smoothMissFrames = 0;

        if (smoothCount == 0)
        {
            PushSmoothSample(rawPos, rawRot);
            outlierCandidateCount = 0;
            filteredPos = rawPos;
            filteredRot = rawRot;
            return;
        }

        Vector3 median = ComputeWindowMedian();
        float jump = Vector3.Distance(rawPos, median);

        if (jump > OutlierJumpMeters)
        {
            if (outlierCandidateCount > 0 && Vector3.Distance(rawPos, outlierCandidatePos) <= OutlierJumpMeters)
            {
                outlierCandidateCount++;
                outlierCandidatePos = Vector3.Lerp(outlierCandidatePos, rawPos, 1f / outlierCandidateCount);
                outlierCandidateRot = Quaternion.Slerp(outlierCandidateRot, rawRot, 1f / outlierCandidateCount);
            }
            else
            {
                outlierCandidateCount = 1;
                outlierCandidatePos = rawPos;
                outlierCandidateRot = rawRot;
            }

            if (outlierCandidateCount >= OutlierConfirmFrames)
            {
                // Deliberate pan to a new surface: reset window cleanly to the new surface.
                smoothCount = 0;
                smoothHead = 0;
                PushSmoothSample(outlierCandidatePos, outlierCandidateRot);
                PushSmoothSample(rawPos, rawRot);
                outlierCandidateCount = 0;
                ComputeWindowAverage(out filteredPos, out filteredRot);
                return;
            }

            // Reject single-frame depth spike and hold the current filtered pose.
            ComputeWindowAverage(out filteredPos, out filteredRot);
            return;
        }

        outlierCandidateCount = 0;
        PushSmoothSample(rawPos, rawRot);
        ComputeWindowAverage(out filteredPos, out filteredRot);
    }

    void PushSmoothSample(Vector3 pos, Quaternion rot)
    {
        smoothSamples[smoothHead] = new SmoothSample { position = pos, rotation = rot };
        smoothHead = (smoothHead + 1) % SmoothWindowSize;
        if (smoothCount < SmoothWindowSize)
            smoothCount++;
    }

    Vector3 ComputeWindowMedian()
    {
        float mx = MedianAxis(0);
        float my = MedianAxis(1);
        float mz = MedianAxis(2);
        return new Vector3(mx, my, mz);
    }

    float MedianAxis(int axis)
    {
        int n = smoothCount;
        for (int i = 0; i < n; i++)
        {
            var p = smoothSamples[i].position;
            medianScratch[i] = axis == 0 ? p.x : (axis == 1 ? p.y : p.z);
        }

        Array.Sort(medianScratch, 0, n);
        int mid = n / 2;
        if ((n & 1) == 1)
            return medianScratch[mid];
        return (medianScratch[mid - 1] + medianScratch[mid]) * 0.5f;
    }

    void ComputeWindowAverage(out Vector3 avgPos, out Quaternion avgRot)
    {
        int n = smoothCount;
        if (n <= 0)
        {
            avgPos = Vector3.zero;
            avgRot = Quaternion.identity;
            return;
        }

        Vector3 sumPos = Vector3.zero;
        Quaternion qRef = smoothSamples[0].rotation;
        Vector4 sumQ = Vector4.zero;

        for (int i = 0; i < n; i++)
        {
            sumPos += smoothSamples[i].position;
            Quaternion q = smoothSamples[i].rotation;
            if (Quaternion.Dot(qRef, q) < 0f)
                q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            sumQ.x += q.x;
            sumQ.y += q.y;
            sumQ.z += q.z;
            sumQ.w += q.w;
        }

        avgPos = sumPos / n;
        float mag = sumQ.magnitude;
        if (mag > 1e-5f)
            avgRot = new Quaternion(sumQ.x / mag, sumQ.y / mag, sumQ.z / mag, sumQ.w / mag);
        else
            avgRot = qRef;
    }
}
