using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProceduralLab.Shaders
{
    // Drives material float properties over time using a sine wave.
    // Uses MaterialPropertyBlock so the original shared material is never cloned.
    public class ShaderParameterAnimator : MonoBehaviour
    {
        [Serializable]
        public class AnimatedProperty
        {
            public string propertyName = "_WaveSpeed";
            [Range(-10, 10)] public float centerValue = 0.5f;
            [Range( 0,  5)]  public float amplitude   = 0.3f;
            [Range( 0,  5)]  public float speed       = 1.0f;
            [Range(-1, 1)]   public float phaseOffset = 0.0f;
        }

        [SerializeField] private Renderer         target;
        [SerializeField] private List<AnimatedProperty> properties = new List<AnimatedProperty>();

        private MaterialPropertyBlock _block;

        private void Awake()
        {
            if (target == null) target = GetComponent<Renderer>();
            _block = new MaterialPropertyBlock();
        }

        private void Update()
        {
            if (target == null || properties == null) return;

            target.GetPropertyBlock(_block);
            foreach (var p in properties)
            {
                if (string.IsNullOrEmpty(p.propertyName)) continue;
                float value = p.centerValue + p.amplitude * Mathf.Sin(Time.time * p.speed + p.phaseOffset * Mathf.PI);
                _block.SetFloat(p.propertyName, value);
            }
            target.SetPropertyBlock(_block);
        }
    }
}
