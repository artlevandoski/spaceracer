using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;

namespace SpaceRacer.Editor
{
    /// <summary>
    /// Unity always compiles its built-in video playback shaders into players. Their source carries a
    /// comment with a web link (an sRGB reference), which Board's offline review flags. Space Racer plays
    /// no video, so every variant of those shaders is stripped from the build.
    /// </summary>
    public class StripVideoShaders : IPreprocessShaders
    {
        public int callbackOrder => 0;

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (shader == null || !shader.name.StartsWith("Hidden/Video")) return;
            data.Clear();
        }
    }
}
