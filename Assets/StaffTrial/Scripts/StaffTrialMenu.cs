using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace InteractiveShowcase.StaffTrial
{
    public sealed class StaffTrialMenu : MonoBehaviour
    {
        public const string ScenePath = "Assets/StaffTrial/Scenes/StaffTrial.unity";
        public const string LoadFailure = "体験を開けませんでした。もう一度お試しください。";
        public const string CloseFailure = "一覧に戻れませんでした。もう一度お試しください。";

        [Serializable]
        private sealed class Mode
        {
            public Button button;
            public string scenePath;
        }

        [SerializeField] private Mode[] modes;
        [SerializeField] private GameObject menu;
        [SerializeField] private Button back;
        [SerializeField] private TMP_Text status;
        [SerializeField] private Camera menuCamera;

        private Scene experience;
        private bool switching;

        private void Awake()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            foreach (var mode in modes)
            {
                string path = mode.scenePath;
                mode.button.onClick.AddListener(() => Open(path));
            }
            back.onClick.AddListener(Return);
            status.text = "";
        }

        private void Open(string path)
        {
            if (!switching && !experience.isLoaded) StartCoroutine(OpenExperience(path));
        }

        private IEnumerator OpenExperience(string path)
        {
            SetSwitching(true);
            status.text = "";
            AsyncOperation load = null;
            try
            {
                var parameters = new LoadSceneParameters(LoadSceneMode.Additive);
#if UNITY_EDITOR
                load = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path, parameters);
#else
                load = SceneManager.LoadSceneAsync(path, parameters);
#endif
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }

            if (load != null) yield return load;
            experience = SceneManager.GetSceneByPath(path);
            if (experience.isLoaded)
            {
                SceneManager.SetActiveScene(experience);
                menu.SetActive(false);
                menuCamera.enabled = false;
                back.gameObject.SetActive(true);
            }
            else status.text = LoadFailure;
            SetSwitching(false);
        }

        private void Return()
        {
            if (!switching && experience.isLoaded) StartCoroutine(CloseExperience());
        }

        private IEnumerator CloseExperience()
        {
            SetSwitching(true);
            status.text = "";
            SceneManager.SetActiveScene(gameObject.scene);
            var unload = SceneManager.UnloadSceneAsync(experience);
            if (unload != null) yield return unload;
            if (experience.isLoaded)
            {
                SceneManager.SetActiveScene(experience);
                status.text = CloseFailure;
            }
            else
            {
                experience = default;
                back.gameObject.SetActive(false);
                menuCamera.enabled = true;
                menu.SetActive(true);
            }
            SetSwitching(false);
        }

        private void SetSwitching(bool value)
        {
            switching = value;
            foreach (var mode in modes) mode.button.interactable = !value;
            back.interactable = !value;
        }
    }
}
