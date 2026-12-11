using UnityEngine;

namespace LSL4Unity.Utils
{
    /// <summary>
    /// Holds a Wi-Fi multicast lock for the lifetime of an Android app.
    /// </summary>
    /// <remarks>
    /// Android discards multicast packets that arrive over Wi-Fi unless an app holds a WifiManager.MulticastLock.
    /// liblsl sends and answers stream queries by multicast.
    /// Without the lock, inlets on the device find no streams, and other computers do not see the device's outlets.
    /// Acquiring the lock requires the CHANGE_WIFI_MULTICAST_STATE permission, which the package adds to the Android manifest.
    /// </remarks>
    static class AndroidMulticastLock
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        // Keep a reference so that the lock stays held until the process ends.
        static AndroidJavaObject multicastLock;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Acquire()
        {
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var context = activity.Call<AndroidJavaObject>("getApplicationContext"))
                using (var wifiManager = context.Call<AndroidJavaObject>("getSystemService", "wifi"))
                {
                    // Devices without Wi-Fi have no WifiManager and need no lock.
                    if (wifiManager == null)
                        return;
                    multicastLock = wifiManager.Call<AndroidJavaObject>("createMulticastLock", "LSL4Unity");
                    multicastLock.Call("setReferenceCounted", false);
                    multicastLock.Call("acquire");
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("LSL4Unity could not acquire a Wi-Fi multicast lock. LSL stream discovery over Wi-Fi may fail. " + e.Message);
            }
        }
#endif
    }
}
