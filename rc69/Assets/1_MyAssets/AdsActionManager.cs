using Raccoon.Controller;
using Raccoon.UI;
using RCKit.Ads;
using System;
using System.Runtime.CompilerServices;
using Unity.VisualScripting;
using UnityEngine;

namespace Raccoon.Ads
{
    public class AdsActionManager : MonoBehaviour
    {
        public static AdsActionManager instance;

        [SerializeField] private bool initialized = false;

        private void Awake()
        {
            instance = this;
            DontDestroyOnLoad(gameObject);
        }

#if USE_ADS


        // placement mặc định = "File.Hàm" của màn gọi (vd "RebirthPopup.OnClickRevive"), do compiler điền.
        // Resolve ngay tại đây, vì nếu để GameAds tự lấy caller thì mọi ad đều thành "AdsActionManager.*".
        public void ShowInterstitialAd(System.Action onDone, System.Action onFail = null, string placement = null,
            [CallerMemberName] string callerMember = "", [CallerFilePath] string callerFile = "")
        {
            if (!GameAds.IsAdsEnabled)
            {
                onDone?.Invoke();
                return;
            }

            var ads = GameAds.Get;
            if (ads == null)
            {
                onDone?.Invoke();
                return;
            }

            ads.ShowInter(success =>
            {
                if (success)
                    onDone?.Invoke();
                else
                    onFail?.Invoke();
            }, GameAds.ResolvePlacement(placement, callerMember, callerFile));
        }

        public void ShowInterOpenAd(System.Action onDone = null, System.Action onFail = null, string placement = null,
            [CallerMemberName] string callerMember = "", [CallerFilePath] string callerFile = "")
        {
            if (!GameAds.IsAdsEnabled)
            {
                onDone?.Invoke();
                return;
            }

            var ads = GameAds.Get;
            if (ads == null)
            {
                onDone?.Invoke();
                return;
            }

            ads.ShowInterOpen(success =>
            {
                if (success)
                    onDone?.Invoke();
                else
                    onFail?.Invoke();
            }, GameAds.ResolvePlacement(placement, callerMember, callerFile));
        }


        public void ShowRewardAds(Action<bool> callback, string placement = null,
            [CallerMemberName] string callerMember = "", [CallerFilePath] string callerFile = "")
        {

            var ads = GameAds.Get;
            if (ads == null)
            {
                callback?.Invoke(false);
                return;
            }
            ads.ShowReward(callback, GameAds.ResolvePlacement(placement, callerMember, callerFile));
        }
#else
        public void ShowRewardAds(Action<bool> callback, string placement = null)
        {
            callback?.Invoke(true);
        }

        public void CheckShowInterstitialAdWithCallback(System.Action onDone)
        {
            onDone?.Invoke();
        }

        public void OnResetTimeCount()
        {
        }

        public void OnStartCountNative()
        {
        }
        
        public void ShowInterstitialAd(Action action)
        {
        }
#endif
    }
}
