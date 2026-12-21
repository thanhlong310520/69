using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System.Collections;
using System.Collections.Generic;
using Raccoon;
#if USE_ADS
using Raccoon.Ads;
using RCKit.Ads.Main;
#endif
public class LoadingScene : MonoBehaviour
{
    [SerializeField] private Slider sliderLoading; // drag Image (fill bar) vào đây
    [SerializeField] private GameObject loadingUI; // drag UI loading panel vào đây
    public string nameNewScene = "Movement";
    public string nameUnScene = "Loading";
    private float multi_speed = 1f;

    public AD_TYPE stopLoad = AD_TYPE.OPEN_AD_FIRST_NATIVE;
    public AD_TYPE adsShow = AD_TYPE.OPEN_AD_FIRST_NATIVE;
    private void Start()
    {
        LoadScene();
    }

    private void LoadScene()
    {
        loadingUI.SetActive(true); // bật UI loading
        sliderLoading.value = 0;
        StartCoroutine(LoadSceneAsync());
        StartCoroutine(WaitInterOpenAd());
    }


    private IEnumerator LoadSceneAsync()
    {
        var delayLoad = 15f;
#if UNITY_EDITOR
        delayLoad = 2f;
#endif
        var timeLoad = 0f;
        var wait = new WaitForEndOfFrame();
        yield return wait;
        multi_speed = 1f;
        var operation = SceneManager.LoadSceneAsync(nameNewScene, LoadSceneMode.Additive);
        operation.allowSceneActivation = false;
        while (timeLoad < delayLoad)
        {
            timeLoad += Time.deltaTime * multi_speed;
            var progress = timeLoad / delayLoad;
            sliderLoading.value = progress;
            yield return wait;
        }

        operation.allowSceneActivation = true;
        while (operation != null && !operation.isDone)
        {
            yield return wait;
        }

        StopCoroutine(WaitInterOpenAd());
#if USE_ADS
        RaccoonAdsManager.Instance.StopLoadingAd(stopLoad);
#endif
        sliderLoading.value = 1f;
        Debug.Log("Load Complete");
        yield return wait;

        SceneManager.UnloadSceneAsync(nameUnScene);
        GameData.Get.checkLoadingScene = true;

#if USE_ADS
        RaccoonAdsManager.Instance.OnLoadingSceneLoaded();  
#endif
    }
    private IEnumerator WaitInterOpenAd()
    {
        var wait = new WaitForSeconds(1f);
        yield return wait;
        while (true)
        {
            yield return wait;

#if USE_ADS
            if (!(RaccoonAdsManager.Instance?.AdsIsReady(adsShow) ?? false)) continue;
            yield return wait;
            RaccoonAdsManager.Instance.ShowAdUntilLoaded(adsShow, false, placement: "loading");
            multi_speed = 10f;
            yield return wait;
#endif
            break;
        }
    }
}
