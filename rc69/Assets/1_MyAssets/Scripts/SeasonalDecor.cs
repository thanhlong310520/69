using System;
using UnityEngine;

/// <summary>
/// Bật/tắt các object con theo mùa (mặc định 1/12 → 10/1, tự vắt qua năm mới).
/// Gắn vào object gốc của bộ trang trí (ví dụ ChristmasDecor). Object gốc phải luôn active.
/// </summary>
public class SeasonalDecor : MonoBehaviour
{
    [Header("Khoảng ngày hiển thị (theo giờ máy)")]
    [Range(1, 12)] public int startMonth = 12;
    [Range(1, 31)] public int startDay = 1;
    [Range(1, 12)] public int endMonth = 1;
    [Range(1, 31)] public int endDay = 10;

    [Tooltip("Luôn bật, bỏ qua ngày (dùng để test)")]
    public bool forceOn;
    [Tooltip("Luôn tắt, bỏ qua ngày")]
    public bool forceOff;

    void Awake() => Apply();

    public bool IsInSeason(DateTime now)
    {
        if (forceOff) return false;
        if (forceOn) return true;
        int today = now.Month * 100 + now.Day;
        int start = startMonth * 100 + startDay;
        int end = endMonth * 100 + endDay;
        // start <= end: cùng năm; ngược lại: vắt qua năm mới
        return start <= end ? (today >= start && today <= end) : (today >= start || today <= end);
    }

    public void Apply()
    {
        bool on = IsInSeason(DateTime.Now);
        foreach (Transform child in transform) child.gameObject.SetActive(on);
    }
}
