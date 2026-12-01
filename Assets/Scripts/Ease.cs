using UnityEngine;

namespace SsrShort {

static class Ease
{
    public static float Smoother(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * x * (x * (x * 6 - 15) + 10);
    }
}

} // namespace SsrShort
