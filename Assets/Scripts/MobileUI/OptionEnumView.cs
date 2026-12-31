using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public class OptionEnumView : MonoBehaviour
{
    [SerializeField] private Button leftButton;
    [SerializeField] private Button rightButton;
    [SerializeField] private Text labelText;
    [SerializeField] private Text enumText;
    
    private UserPreferences.IntPreference intPreference;
    
    private string[] enumNames;
    private List<int> enumValues;
    private bool useValuesInsteadOfNames;
    private bool usePercentage;
    private string unavailable;

    public string Label => labelText.text;
    public string ValueText => enumText.text;
    /// <summary>Why the client can't use this setting, or null if it can.</summary>
    public string Unavailable => unavailable;

    public void Initialize(Type enumType, UserPreferences.IntPreference intPreference, string labelText, bool useValuesInsteadOfNames, bool usePercentage)
    {
        this.intPreference = intPreference;
        this.useValuesInsteadOfNames = useValuesInsteadOfNames;
        this.usePercentage = usePercentage;
        this.labelText.text = labelText;

        intPreference.ValueChanged += OnValueChanged;

        enumNames = Enum.GetNames(enumType);
        enumValues = Enum.GetValues(enumType).Cast<int>().ToList();

        UpdateText();

        leftButton.onClick.AddListener(OnLeftButtonClicked);
        rightButton.onClick.AddListener(OnRightButtonClicked);
    }

    private void OnValueChanged(int value)
    {
        UpdateText();
    }

    public void SetInteractable(bool interactable)
    {
        leftButton.interactable = interactable;
        rightButton.interactable = interactable;
        enumText.color = interactable ? Color.black : Color.gray;
    }

    /// <summary>For a setting that the client can't use: greyed out, with the reason in place of its value.</summary>
    public void SetUnavailable(string reason)
    {
        unavailable = reason;
        SetInteractable(false);
        // Two lines, as large as fits
        enumText.lineSpacing = 1;
        enumText.verticalOverflow = VerticalWrapMode.Truncate;
        enumText.resizeTextMinSize = 6;
        enumText.resizeTextMaxSize = 11;
        UpdateText();
    }

    private void UpdateText()
    {
        if (unavailable != null)
        {
            enumText.text = unavailable;
            return;
        }

        string text;
        if (useValuesInsteadOfNames)
        {
            var value = intPreference.CurrentValue;
            if (usePercentage)
            {
                var floatValue = value / 100f;
                text = floatValue.ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                text = value.ToString();
            }
        }
        else
        {
            var index = enumValues.IndexOf(intPreference.CurrentValue);
            if (index > -1)
            {
                text = enumNames[index].Replace("_", "");
            }
            else
            {
                text = "Invalid";
                Debug.LogWarning($"Could not find valid enum value for {intPreference.CurrentValue}");
            }
        }

        enumText.text = text;
    }

    private void OnLeftButtonClicked()
    {
        UpdateValue(-1);
    }
    
    private void OnRightButtonClicked()
    {
        UpdateValue(1);
    }

    /// <param name="direction">1 for the next value, -1 for the one before.</param>
    public void UpdateValue(int direction)
    {
        var index = enumValues.IndexOf(intPreference.CurrentValue);
        index += direction;
        
        //Wrap around
        if (index < 0)
        {
            index += enumNames.Length;
        }
        else if (index >= enumNames.Length)
        {
            index -= enumNames.Length;
        }
        
        intPreference.CurrentValue = enumValues[index];
    }
}