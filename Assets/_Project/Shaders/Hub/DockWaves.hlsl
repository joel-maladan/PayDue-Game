float DockSurface(float x, float t, float amplitude)
{
    float wave = 0.55 * sin(x / 9.0 + t * 1.8) + 0.45 * sin(x / 4.0 - t * 2.6);
    return amplitude + floor(amplitude * wave + 0.5);
}
