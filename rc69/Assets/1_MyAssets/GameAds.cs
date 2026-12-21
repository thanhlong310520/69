using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Raccoon;
using UnityEngine;

#if ENABLE_RACCOON_JNATIVE
using RCKit.Ads.Main;


#endif

#if ENABLE_RACCOON_ADMOB
using RCKit.Ads.AdMob;
#endif

#if USING_INAPPREVIEW
using Raccoon.GameService;
#endif

namespace RCKit.Ads
{
    public class GameAds : MonoBehaviour
    {

        public AD_TYPE openAdsFist = AD_TYPE.OPEN_AD_FIRST_NATIVE;
        public AD_TYPE inter = AD_TYPE.OPEN_AD_FIRST_NATIVE;
        public AD_TYPE banner = AD_TYPE.BANNER_NATIVE;
        public AD_TYPE interOpen_Second = AD_TYPE.OPEN_AD_FIRST_NATIVE;
        public AD_TYPE reward = AD_TYPE.OPEN_AD_FIRST_NATIVE;
        public bool IsInterstitialForceNativeAvailable =>
            IsAdsEnabled && RaccoonAdsManager.Instance.AdsIsReady(inter);

        public static GameAds Get { get; private set; }
        public static bool IsAdsEnabled => PlayerData.Get == null || (PlayerData.Get.isOnAds && !PlayerData.Get.isVipIAP);

        //(old) IsAdsEnabled => PlayerData.Get == null || (PlayerData.Get.isOnAds && !PlayerData.Get.isVipIAP);

        bool canShowAppOpen;
        private void Awake()
        {
            if (Get != null && Get != this)
            {
                Destroy(gameObject);
                return;
            }
            Get = this;
        }
        public void Start()
        {
            RaccoonAdsManager.Instance.Initialize(() =>
            {
                if (IsAdsEnabled)
                {
                    Debug.Log("Init Ads");
                    RaccoonAdsManager.Instance.PreloadAdsWaitShow(openAdsFist);
                }
                else
                {
                    RemoveAds();
                }
            });
            
            SetEventInappReview();  
        }
        void SetEventInappReview()
        {
#if USING_INAPPREVIEW
            GameInappReview.OnBeforeShowReview += () =>
            {
                RaccoonAdsManager.Instance.SetStopTrackingPaused();
            };
#endif

        }
        public void RemoveAds()
        {
            RaccoonAdsManager.Instance.SetAdsRemoved();
        }
        public void HideBanner()
        {
            RaccoonAdsManager.Instance.HideBanner(banner);
        }
        public void ShowBanner()
        {
            RaccoonAdsManager.Instance.ShowBanner(banner);
        }
        public void ShowInter(System.Action<bool> onComplete = null, string placement = null,
            [CallerMemberName] string callerMember = "", [CallerFilePath] string callerFile = "")
        {
            RaccoonAdsManager.Instance.ShowAd(inter, onComplete,
                placement: ResolvePlacement(placement, callerMember, callerFile));
        }
        public void ShowInterOpen(System.Action<bool> onComplete = null, string placement = null,
            [CallerMemberName] string callerMember = "", [CallerFilePath] string callerFile = "")
        {
            RaccoonAdsManager.Instance.ShowAd(interOpen_Second, onComplete,
                placement: ResolvePlacement(placement, callerMember, callerFile));
        }
        public void ShowReward(System.Action<bool> onComplete, string placement = null,
            [CallerMemberName] string callerMember = "", [CallerFilePath] string callerFile = "")
        {
            RaccoonAdsManager.Instance.ShowAd(reward, onComplete,
                placement: ResolvePlacement(placement, callerMember, callerFile));
        }

        // CallerFilePath được ghi lúc compile trên Windows (dấu '\'), còn trên Android/iOS
        // Path chỉ hiểu '/', nên kit trả về cả đường dẫn máy build làm placement.
        // Đổi '\' -> '/' trước để placement chỉ còn "File.Hàm" (vd "RebirthPopup.OnClickRevive").
        // Public để AdsActionManager resolve theo màn gọi thật rồi truyền placement xuống đây.
        public static string ResolvePlacement(string placement, string callerMember, string callerFile)
        {
            return RaccoonAdsManager.ResolvePlacement(placement, callerMember,
                string.IsNullOrEmpty(callerFile) ? callerFile : callerFile.Replace('\\', '/'));
        }

    }
}
