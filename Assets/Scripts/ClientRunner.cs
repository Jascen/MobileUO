using System;
using MobileUO;
using PreferenceEnums;
using UnityEngine;

/// <summary>Runs TazUO for the server that the player chose, and connects it to MobileUO's joystick, buttons and menu.</summary>
public class ClientRunner : MonoBehaviour
{
	[SerializeField]
	private MobileJoystick movementJoystick;
	[SerializeField]
	private bool showMovementJoystickOnNonMobilePlatforms;
	[SerializeField]
	private float[] joystickDeadZoneValues;
	[SerializeField]
	private float[] joystickRunThresholdValues;
	[SerializeField]
	private GameObject modifierKeyButtonsParent;
	[SerializeField]
	private ModifierKeyButtonPresenter ctrlKeyButtonPresenter;
	[SerializeField]
	private ModifierKeyButtonPresenter altKeyButtonPresenter;
	[SerializeField]
	private ModifierKeyButtonPresenter shiftKeyButtonPresenter;
	[SerializeField]
	private UnityEngine.UI.Button escButton;

	private bool isGameScene;

	public Action<string> OnError;
	public Action OnExiting;
	public Action<bool> SceneChanged;

	private void Awake()
	{
		UserPreferences.JoystickDeadZone.ValueChanged += OnJoystickDeadZoneChanged;
		UserPreferences.ShowModifierKeyButtons.ValueChanged += OnShowModifierKeyButtonsChanged;
		OnJoystickDeadZoneChanged(UserPreferences.JoystickDeadZone.CurrentValue);
		modifierKeyButtonsParent.SetActive(false);

		escButton.onClick.AddListener(TazUOClient.PressEscape);
		ArrowKeyBar.Create((RectTransform) modifierKeyButtonsParent.transform);
	}

	private void OnDisable()
	{
		if (modifierKeyButtonsParent != null)
		{
			modifierKeyButtonsParent.SetActive(false);
		}
		if (movementJoystick != null)
		{
			movementJoystick.gameObject.SetActive(false);
		}
	}

	// They would lie on top of the list of windows, except above the on-screen keyboard. See ArrowKeyBar.
	private static bool ModifierKeysFit => TazUOClient.IsMenuOpen == false || TazUOClient.KeyboardTop != null;

	private void OnShowModifierKeyButtonsChanged(int currentValue)
	{
		modifierKeyButtonsParent.SetActive(TazUOClient.IsRunning && ModifierKeysFit && currentValue == (int) ShowModifierKeyButtons.On);
	}

	private void OnJoystickDeadZoneChanged(int currentValue)
	{
		movementJoystick.deadZone = joystickDeadZoneValues[currentValue];
	}

	private static void UpdateFrameRate()
	{
		var frameRate = UserPreferences.TargetFrameRate.CurrentValue;
		if (frameRate == (int) TargetFrameRates.InGameFPS)
		{
			frameRate = TazUOClient.FrameRate;
		}
		if (Application.targetFrameRate != frameRate)
		{
			Application.targetFrameRate = frameRate;
		}
	}

	private void Update()
	{
		if (TazUOClient.IsRunning == false)
			return;

		UpdateFrameRate();
		UpdateMovementJoystick();
		OnShowModifierKeyButtonsChanged(UserPreferences.ShowModifierKeyButtons.CurrentValue);
		// A key that can't be seen isn't held
		var keysShown = ModifierKeysFit;
		TazUOClient.HoldKeys(keysShown && ctrlKeyButtonPresenter.ToggledOn, keysShown && altKeyButtonPresenter.ToggledOn, keysShown && shiftKeyButtonPresenter.ToggledOn);

		if (TazUOClient.Tick(UnityEngine.Time.unscaledDeltaTime) == false)
		{
			OnGameExited();
			return;
		}

		if (isGameScene != TazUOClient.IsInGame)
		{
			isGameScene = TazUOClient.IsInGame;
			SceneChanged?.Invoke(isGameScene);
		}
	}

	private void OnPostRender()
	{
		if (TazUOClient.IsRunning)
		{
			TazUOClient.Present();
		}
	}

	private void OnApplicationFocus(bool focused)
	{
		if (TazUOClient.IsRunning)
		{
			TazUOClient.FocusChanged(focused);
		}
	}

	private void OnDestroy()
	{
		TazUOClient.Stop();
	}

	public void StartGame(ServerConfiguration config)
	{
		try
		{
			// Only used in the Unity Editor, where the game files may be somewhere else
			var uoFolder = Application.isMobilePlatform ? null : config.ClientPathForUnityEditor;
			TazUOClient.Start(config.GetPathToSaveFiles(), uoFolder, config.ClientVersion, config.UoServerUrl,
				ushort.Parse(config.UoServerPort), config.UseEncryption, true);

			SetEdgeSwipes(true);
			OnShowModifierKeyButtonsChanged(UserPreferences.ShowModifierKeyButtons.CurrentValue);
			isGameScene = false;
			SceneChanged?.Invoke(false);
		}
		catch (Exception e)
		{
			Debug.LogException(e);
			OnError?.Invoke(e.ToString());
		}
	}

	public static void Login()
	{
		TazUOClient.LogIn();
	}

	// MobileUO: add a way to quit from Login when a shard doesn't have a Quit button in the login gump
	public static void Quit()
	{
		TazUOClient.Quit();
	}

	private void UpdateMovementJoystick()
	{
		var wanted = (Application.isMobilePlatform || showMovementJoystickOnNonMobilePlatforms)
		             && UserPreferences.UseMouseOnMobile.CurrentValue == 0;
		Vector2? centre = wanted ? movementJoystick.transform.position : (Vector2?) null;
		TazUOClient.UseJoystick(centre, movementJoystick.Input, joystickRunThresholdValues[UserPreferences.JoystickRunThreshold.CurrentValue]);

		var show = wanted && TazUOClient.ShowsJoystick;
		if (movementJoystick.gameObject.activeSelf != show)
		{
			movementJoystick.gameObject.SetActive(show);
		}
	}

	// A swipe from an edge goes to the game first, and the system only gets the second one
	private static void SetEdgeSwipes(bool forGame)
	{
#if UNITY_IOS
		UnityEngine.iOS.Device.deferSystemGesturesMode = forGame ? UnityEngine.iOS.SystemGestureDeferMode.All : UnityEngine.iOS.SystemGestureDeferMode.None;
#endif
	}

	private void OnGameExited()
	{
		SetEdgeSwipes(false);
		isGameScene = false;
		OnExiting?.Invoke();
	}
}
