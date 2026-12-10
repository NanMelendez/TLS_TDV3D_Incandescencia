/*
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;

public class PuzzleSignalReceiver : PuzzleComponent, IPuzzleProgressProvider
{
	[SerializeField] private List<PuzzleComponent> puzzleActivators = new();
	public UnityEvent OnActivated;
	public UnityEvent OnDeactivated;

    public event Action<int, int> OnProgressChanged;
	public int MaxProgress => puzzleActivators.Count;
	public int CurrentProgress => puzzleActivators.Cast<IPuzzleActivator>().Count(activator => activator.IsActive);

	private void Awake()
	{
		foreach (IPuzzleActivator activator in puzzleActivators.Cast<IPuzzleActivator>())
			activator.OnStateChanged += OnActivatorStateChanged;
    }

    private void OnDestroy()
    {
		foreach (IPuzzleActivator activator in puzzleActivators.Cast<IPuzzleActivator>())
			activator.OnStateChanged -= OnActivatorStateChanged;
    }

    private void OnActivatorStateChanged(bool newState)
	{
		OnProgressChanged?.Invoke(CurrentProgress, MaxProgress);
		EvaluateState();
	}

	private void EvaluateState()
	{
		bool allActive = puzzleActivators.Count > 0 && puzzleActivators.Cast<IPuzzleActivator>().All(activator => activator.IsActive);

		if (allActive != isActive)
		{
			if (allActive)
			{
                Activate();
				AudioManager.Instance.SFXSecret();
            }
			else
			{
                Deactivate();
				AudioManager.Instance.SFXDeactivation();
            }

			if (isActive)
				OnActivated?.Invoke();
			else
				OnDeactivated?.Invoke();
		}
	}
}
*/


using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;

public class PuzzleSignalReceiver : PuzzleComponent, IPuzzleProgressProvider
{
    [Header("Manual Activators")]
    [SerializeField]
    private List<PuzzleComponent> puzzleActivators = new List<PuzzleComponent>();

    public UnityEvent OnActivated;
    public UnityEvent OnDeactivated;

    public event Action<int, int> OnProgressChanged;

    private readonly HashSet<IPuzzleActivator> registeredActivators =
        new HashSet<IPuzzleActivator>();

    public int MaxProgress => registeredActivators.Count;

    public int CurrentProgress =>
        registeredActivators.Count(activator => activator.IsActive);

    private void Awake()
    {
        RegisterManualActivators();
    }

    private void OnDestroy()
    {
        UnsubscribeAll();
    }

    // =========================================================
    // REGISTRO MANUAL
    // =========================================================

    private void RegisterManualActivators()
    {
        foreach (PuzzleComponent component in puzzleActivators)
        {
            RegisterActivator(component);
        }
    }

    // =========================================================
    // REGISTRO DE PUZZLES GENERADOS
    // =========================================================

    public void SetGeneratedActivators(
        IEnumerable<GameObject> generatedObjects)
    {
        // Desconectar los eventos anteriores.
        UnsubscribeAll();

        // Mantener los activadores asignados manualmente.
        RegisterManualActivators();

        if (generatedObjects != null)
        {
            foreach (GameObject generatedObject in generatedObjects)
            {
                if (generatedObject == null)
                    continue;

                MonoBehaviour[] components =
                    generatedObject.GetComponentsInChildren<MonoBehaviour>(true);

                foreach (MonoBehaviour component in components)
                {
                    if (component == null)
                        continue;

                    if (component is IPuzzleActivator activator)
                    {
                        RegisterActivator(activator);
                    }
                }
            }
        }

        // Actualizar el progreso después del registro.
        OnProgressChanged?.Invoke(CurrentProgress, MaxProgress);

        EvaluateState();
    }

    // =========================================================
    // REGISTRAR UN ACTIVADOR
    // =========================================================

    private void RegisterActivator(IPuzzleActivator activator)
    {
        if (activator == null)
            return;

        if (!registeredActivators.Add(activator))
            return;

        activator.OnStateChanged += OnActivatorStateChanged;
    }

    private void RegisterActivator(PuzzleComponent component)
    {
        if (component == null)
            return;

        if (component is IPuzzleActivator activator)
        {
            RegisterActivator(activator);
        }
        else
        {
            Debug.LogWarning(
                $"{component.name} no implementa IPuzzleActivator.",
                component
            );
        }
    }

    // =========================================================
    // DESCONEXIÓN DE EVENTOS
    // =========================================================

    private void UnsubscribeAll()
    {
        foreach (IPuzzleActivator activator in registeredActivators)
        {
            if (activator != null)
                activator.OnStateChanged -= OnActivatorStateChanged;
        }

        registeredActivators.Clear();
    }

    // =========================================================
    // CAMBIOS DE ESTADO
    // =========================================================

    private void OnActivatorStateChanged(bool newState)
    {
        OnProgressChanged?.Invoke(CurrentProgress, MaxProgress);

        EvaluateState();
    }

    // =========================================================
    // EVALUACIÓN DEL PUZZLE
    // =========================================================

    private void EvaluateState()
    {
        bool allActive =
            registeredActivators.Count > 0 &&
            registeredActivators.All(activator => activator.IsActive);

        if (allActive == isActive)
            return;

        if (allActive)
        {
            Activate();

            if (AudioManager.Instance != null)
                AudioManager.Instance.SFXSecret();
        }
        else
        {
            Deactivate();

            if (AudioManager.Instance != null)
                AudioManager.Instance.SFXDeactivation();
        }

        if (isActive)
            OnActivated?.Invoke();
        else
            OnDeactivated?.Invoke();
    }
}
