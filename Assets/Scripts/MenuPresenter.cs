using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using MobileUO;
using PreferenceEnums;
using UnityEngine;
using UnityEngine.UI;

public class MenuPresenter : MonoBehaviour
{
    [SerializeField] private Button menuButton;
    [SerializeField] private RectTransform listTransform;
    [SerializeField] private Vector3 listOpenPosition;
    [SerializeField] private Vector3 listClosedPosition;
    [SerializeField] private float listTweenDuration;
    [SerializeField] private OptionEnumView optionEnumViewInstance;
    [SerializeField] private Text headerTemplate;
    [SerializeField] private GameObject customizeJoystickButtonGameObject;
    [SerializeField] private GameObject loginButtonGameObject;
    [SerializeField] private GameObject quitButtonGameObject;
    [SerializeField] private GameObject showConsoleButtonGameObject;
    [SerializeField] private ClientRunner clientRunner;

    private readonly List<OptionEnumView> optionEnumViews = new List<OptionEnumView>();
    
    private GameObject gameViewSizeOption;
    private GameObject copyCrashReportButton;
    private GameObject saveCrashReportButton;
    private bool menuOpened;

    void Awake()
    {
        menuButton.onClick.AddListener(OnMenuButtonClicked);
        
        //Only show login/quit buttons when UO client is running and we're in the login scene
        quitButtonGameObject.transform.SetAsFirstSibling();
        quitButtonGameObject.SetActive(false);
        loginButtonGameObject.transform.SetAsFirstSibling();
        loginButtonGameObject.SetActive(false);

        // While playing, the same settings are on a page of TazUO's list of windows
        TazUOClient.ClearMenu();

        AddHeader("MobileUO Menu");
        AddOption(typeof(ShowCloseButtons), UserPreferences.ShowCloseButtons, "Close Buttons", false, false, "Use a second finger");
        AddOption(typeof(ShowModifierKeyButtons), UserPreferences.ShowModifierKeyButtons, "Show Modifier Key Buttons", false, false);
        AddOption(typeof(EnableAssistant), UserPreferences.EnableAssistant, "Enable Assistant", false, false, "TazUO has its own");

        AddHeader("Graphics");
        AddOption(typeof(ScaleSizes), UserPreferences.ScaleSize, "View Scale", true, true);
        gameViewSizeOption = AddOption(typeof(GameViewSizes), UserPreferences.GameViewSize, "Game View Size", true, true).gameObject;
        AddOption(typeof(EnlargeSmallButtons), UserPreferences.EnlargeSmallButtons, "Enlarge Small Buttons", false, false, "Not in TazUO");
        AddOption(typeof(ForceUseXbr), UserPreferences.ForceUseXbr, "Force Use Xbr", false, false, "In TazUO's Options, Video");
        AddOption(typeof(TextureFilterMode), UserPreferences.TextureFiltering, "Texture Filtering", false, false, "In TazUO's Options, Video");

        AddHeader("Input");
        AddOption(typeof(ContainerItemSelection), UserPreferences.ContainerItemSelection, "Container Item Selection", false, false, "Not in TazUO");
        AddOption(typeof(VisualizeFingerInput), UserPreferences.VisualizeFingerInput, "Visualize Finger Input", false, false);
        AddOption(typeof(UseMouseOnMobile), UserPreferences.UseMouseOnMobile, "Use Mouse", false, false);
        AddOption(typeof(DisableTouchscreenKeyboardOnMobile), UserPreferences.DisableTouchscreenKeyboardOnMobile, "Disable Touchscreen Keyboard", false, false);
        AddOption(typeof(ShowArrowKeys), UserPreferences.ShowArrowKeys, "Arrow Keys Above Keyboard", false, false);
        AddOption(typeof(JoystickSizes), UserPreferences.JoystickSize, "Joystick Size", false, false);
        AddOption(typeof(JoystickOpacity), UserPreferences.JoystickOpacity, "Joystick Opacity", false, false);
        AddOption(typeof(JoystickDeadZone), UserPreferences.JoystickDeadZone, "Joystick DeadZone", false, false);
        AddOption(typeof(JoystickRunThreshold), UserPreferences.JoystickRunThreshold, "Joystick Run Threshold", false, false);
        AddOption(typeof(UseLegacyJoystick), UserPreferences.UseLegacyJoystick, "Use Legacy Joystick", false, false);
        AddOption(typeof(JoystickCancelsFollow), UserPreferences.JoystickCancelsFollow, "Joystick Cancels Follow", false, false);
        
        //Only show customize joystick button when UO client is running and we're in the game scene
        customizeJoystickButtonGameObject.transform.SetAsLastSibling();
        customizeJoystickButtonGameObject.SetActive(false);
        TazUOClient.AddMenuButton("Customize Joystick", () => customizeJoystickButtonGameObject.GetComponent<Button>().onClick.Invoke());

        AddHeader("Developer");
        AddOption(typeof(ShowErrorDetails), UserPreferences.ShowErrorDetails, "Show Error Details", false, false);
        AddOption(typeof(UseDrawTexture), UserPreferences.UseDrawTexture, "Use DrawTexture", false, false, "Not in TazUO");
        AddOption(typeof(UseSpriteSheet), UserPreferences.UseSpriteSheet, "Use Sprite Sheets", false, false, "Not in TazUO");
        AddOption(typeof(SpriteSheetSize), UserPreferences.SpriteSheetSize, "Sprite Sheet Size", false, false, "Not in TazUO");
        AddOption(typeof(UseProfiler), UserPreferences.UseProfiler, "Use Profiler", false, false, "Not in TazUO");

        showConsoleButtonGameObject.transform.SetAsLastSibling();
        TazUOClient.AddMenuButton("Show Console", () => showConsoleButtonGameObject.GetComponent<Button>().onClick.Invoke());

        copyCrashReportButton = AddButton("Copy Crash Report", () => StartCoroutine(CopyCrashReport()));
        saveCrashReportButton = AddButton("Save Crash Report", TazUOClient.SaveCrashReport);
        TazUOClient.AddMenuButton("Copy Crash Report", () => StartCoroutine(CopyCrashReport()), () => TazUOClient.HasCrashReport);
        TazUOClient.AddMenuButton("Save Crash Report", TazUOClient.SaveCrashReport, () => TazUOClient.HasCrashReport);

        clientRunner.SceneChanged += OnUoSceneChanged;

        //Options that are hidden by default
        optionEnumViewInstance.gameObject.SetActive(false);
        headerTemplate.gameObject.SetActive(false);
    }   

    private void OnUoSceneChanged(bool isGameScene)
    {
        customizeJoystickButtonGameObject.SetActive(isGameScene);
        loginButtonGameObject.SetActive(isGameScene == false);
        quitButtonGameObject.SetActive(isGameScene == false);

        if (isGameScene && menuOpened)
        {
            SlideList(false);
        }
    }

    // The game can only be smaller than the screen where there is room for that, such as on a tablet
    private void Update()
    {
        gameViewSizeOption.SetActive(TazUOClient.HasRoomAroundGame);
        // It would lie on top of the page, and the list has a Close button
        menuButton.targetGraphic.enabled = TazUOClient.IsMenuOpen == false;

        var hasCrashReport = TazUOClient.HasCrashReport;
        copyCrashReportButton.SetActive(hasCrashReport);
        saveCrashReportButton.SetActive(hasCrashReport);
    }

    /// <param name="unavailable">Why TazUO can't use this setting, if it can't.</param>
    private OptionEnumView AddOption(System.Type enumType, UserPreferences.IntPreference preference, string label, bool useValuesInsteadOfNames, bool usePercentage, string unavailable = null)
    {
        var instance = GetOptionEnumViewInstance();
        instance.Initialize(enumType, preference, label, useValuesInsteadOfNames, usePercentage);
        if (unavailable != null)
        {
            instance.SetUnavailable(unavailable);
        }
        TazUOClient.AddMenuOption(instance, preference == UserPreferences.GameViewSize ? () => TazUOClient.HasRoomAroundGame : null);
        return instance;
    }

    private OptionEnumView GetOptionEnumViewInstance()
    {
        var instance = Instantiate(optionEnumViewInstance.gameObject, optionEnumViewInstance.transform.parent).GetComponent<OptionEnumView>();
        optionEnumViews.Add(instance);
        return instance;
    }

    /// <summary>A button that looks like Show Console, below all that is in the list so far.</summary>
    private GameObject AddButton(string label, UnityEngine.Events.UnityAction pressed)
    {
        // Without what makes the original show the console
        var button = Instantiate(showConsoleButtonGameObject, showConsoleButtonGameObject.transform.parent);
        foreach (var script in button.GetComponents<MonoBehaviour>())
        {
            if (script is Button == false && script is Graphic == false)
            {
                Destroy(script);
            }
        }

        button.name = label;
        button.GetComponentInChildren<Text>().text = label;
        var click = new Button.ButtonClickedEvent();
        click.AddListener(pressed);
        button.GetComponent<Button>().onClick = click;
        button.transform.SetAsLastSibling();
        return button;
    }

    private IEnumerator CopyCrashReport()
    {
        var label = copyCrashReportButton.GetComponentInChildren<Text>();
        label.text = TazUOClient.CopyCrashReport() ? "Copied" : "Couldn't Read It";
        yield return new WaitForSecondsRealtime(2);
        label.text = "Copy Crash Report";
    }

    private void AddHeader(string title)
    {
        var header = Instantiate(headerTemplate, optionEnumViewInstance.transform.parent);
        header.text = title;
        header.gameObject.SetActive(true);
        header.transform.SetAsLastSibling();
        TazUOClient.AddMenuHeader(title);
    }

    private void OnMenuButtonClicked()
    {
        if (TazUOClient.IsInGame)
        {
            TazUOClient.OpenMenu();
            return;
        }

        SlideList(!menuOpened);
    }

    private void SlideList(bool open)
    {
        menuOpened = open;

        DOTween.Kill(listTransform);

        if (menuOpened)
        {
            listTransform.DOLocalMove(listOpenPosition, listTweenDuration);
        }
        else
        {
            listTransform.DOLocalMove(listClosedPosition, listTweenDuration);
        }
    }
}
