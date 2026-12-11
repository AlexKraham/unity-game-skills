using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Core
{
    /// <summary>What the game needs from a player. Tests and bots supply their own.</summary>
    public interface IGameInput
    {
        /// <summary>Movement intent on the ground plane, length at most 1. X is right, Y is away from the camera.</summary>
        Vector2 Move { get; }

        bool DashHeld { get; }
    }

    /// <summary>
    /// Keyboard, gamepad and on-screen touch controls behind one set of actions.
    /// The touch stick and button drive a virtual gamepad, so they need no code here.
    /// </summary>
    public sealed class GameInput : IGameInput, IDisposable
    {
        readonly InputAction m_Move;
        readonly InputAction m_Dash;
        readonly InputAction m_ToggleDebug;

        public GameInput()
        {
            m_Move = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
            m_Move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            m_Move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");
            m_Move.AddBinding("<Gamepad>/leftStick");

            m_Dash = new InputAction("Dash", InputActionType.Button);
            m_Dash.AddBinding("<Keyboard>/space");
            m_Dash.AddBinding("<Keyboard>/leftShift");
            m_Dash.AddBinding("<Keyboard>/rightShift");
            m_Dash.AddBinding("<Gamepad>/buttonSouth");

            m_ToggleDebug = new InputAction("ToggleDebug", InputActionType.Button, "<Keyboard>/f1");

            m_Move.Enable();
            m_Dash.Enable();
            m_ToggleDebug.Enable();
        }

        public Vector2 Move => Vector2.ClampMagnitude(m_Move.ReadValue<Vector2>(), 1f);

        public bool DashHeld => m_Dash.IsPressed();

        public bool ToggleDebugPressed => m_ToggleDebug.WasPressedThisFrame();

        public void Dispose()
        {
            m_Move.Dispose();
            m_Dash.Dispose();
            m_ToggleDebug.Dispose();
        }
    }
}
