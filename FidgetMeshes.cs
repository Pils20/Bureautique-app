using System;
using System.Collections.Generic;

namespace BureautiqueApp;

/// <summary>
/// Une forme 3D « brute » : des points, leurs normales (sens de la surface, pour la lumière)
/// et des triangles. Indépendant de WPF : on peut la tester / l'exporter facilement.
/// </summary>
public sealed class MeshData
{
    public readonly List<(double X, double Y, double Z)> Positions = new();
    public readonly List<(double X, double Y, double Z)> Normals = new();
    public readonly List<int> Indices = new();

    public int Add(double x, double y, double z, double nx, double ny, double nz)
    {
        double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        if (len < 1e-12) { nx = 0; ny = 0; nz = 1; len = 1; }
        Positions.Add((x, y, z));
        Normals.Add((nx / len, ny / len, nz / len));
        return Positions.Count - 1;
    }

    public void Triangle(int a, int b, int c)
    {
        Indices.Add(a);
        Indices.Add(b);
        Indices.Add(c);
    }

    /// <summary>Ajoute une autre forme dans celle-ci.</summary>
    public MeshData Merge(MeshData other)
    {
        int offset = Positions.Count;
        Positions.AddRange(other.Positions);
        Normals.AddRange(other.Normals);
        foreach (int i in other.Indices) Indices.Add(i + offset);
        return this;
    }
}

/// <summary>
/// Fabrique les formes du fidget cube. Convention : les triangles tournent dans le sens
/// inverse des aiguilles d'une montre vus de l'extérieur (c'est la face visible pour WPF).
/// Pour les pièces posées sur une face du cube : X = droite, Y = haut, Z = vers l'extérieur.
/// </summary>
public static class FidgetMeshes
{
    /// <summary>Profil d'une forme de révolution : rayon, hauteur, et direction de la normale (rayon, hauteur).</summary>
    public readonly record struct ProfilePoint(double R, double Z, double NR, double NZ);

    // =====================================================================
    //  Cube aux bords arrondis
    // =====================================================================

    /// <summary>Boîte aux arêtes arrondies (demi-tailles sx, sy, sz ; rayon d'arrondi r).</summary>
    public static MeshData RoundedBox(double sx, double sy, double sz, double r, int res)
    {
        var mesh = new MeshData();
        // (normale, axe a, axe b) avec a × b = normale → triangles bien orientés.
        var faces = new (int[] N, int[] A, int[] B)[]
        {
            (new[] { 0, 0, 1 }, new[] { 1, 0, 0 }, new[] { 0, 1, 0 }),
            (new[] { 0, 0, -1 }, new[] { 0, 1, 0 }, new[] { 1, 0, 0 }),
            (new[] { 1, 0, 0 }, new[] { 0, 1, 0 }, new[] { 0, 0, 1 }),
            (new[] { -1, 0, 0 }, new[] { 0, 0, 1 }, new[] { 0, 1, 0 }),
            (new[] { 0, 1, 0 }, new[] { 0, 0, 1 }, new[] { 1, 0, 0 }),
            (new[] { 0, -1, 0 }, new[] { 1, 0, 0 }, new[] { 0, 0, 1 }),
        };
        double[] half = { sx, sy, sz };
        double[] inner = { sx - r, sy - r, sz - r };

        foreach (var (n, a, b) in faces)
        {
            int start = mesh.Positions.Count;
            for (int i = 0; i <= res; i++)
            {
                for (int j = 0; j <= res; j++)
                {
                    // Point sur la boîte « carrée »…
                    double u = Spread(-1 + 2.0 * i / res), v = Spread(-1 + 2.0 * j / res);
                    var p = new double[3];
                    var q = new double[3];
                    for (int k = 0; k < 3; k++)
                    {
                        p[k] = (n[k] + a[k] * u + b[k] * v) * half[k];
                        q[k] = Math.Clamp(p[k], -inner[k], inner[k]);
                    }
                    // …ramené sur la « peau » arrondie : centre intérieur + rayon dans la bonne direction.
                    double dx = p[0] - q[0], dy = p[1] - q[1], dz = p[2] - q[2];
                    double len = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (len < 1e-9) { dx = n[0]; dy = n[1]; dz = n[2]; len = 1; }
                    dx /= len; dy /= len; dz /= len;
                    mesh.Add(q[0] + dx * r, q[1] + dy * r, q[2] + dz * r, dx, dy, dz);
                }
            }
            int w = res + 1;
            for (int i = 0; i < res; i++)
            {
                for (int j = 0; j < res; j++)
                {
                    int v00 = start + i * w + j, v10 = start + (i + 1) * w + j;
                    int v11 = start + (i + 1) * w + j + 1, v01 = start + i * w + j + 1;
                    mesh.Triangle(v00, v10, v11);
                    mesh.Triangle(v00, v11, v01);
                }
            }
        }
        return mesh;
    }

    /// <summary>Resserre la grille près des bords (là où ça s'arrondit) pour des courbes bien lisses.</summary>
    private static double Spread(double t) => Math.Sign(t) * (1 - Math.Pow(1 - Math.Abs(t), 1.6));

    // =====================================================================
    //  Formes de révolution (cylindres, sphères, disques)
    // =====================================================================

    /// <summary>Fait tourner un profil autour de l'axe Z (centré en cx, cy).</summary>
    public static MeshData Revolve(IReadOnlyList<ProfilePoint> profile, int segments, double cx = 0, double cy = 0)
    {
        var mesh = new MeshData();
        int w = segments + 1;
        foreach (var p in profile)
        {
            for (int s = 0; s <= segments; s++)
            {
                double phi = 2 * Math.PI * s / segments;
                double c = Math.Cos(phi), sn = Math.Sin(phi);
                mesh.Add(cx + p.R * c, cy + p.R * sn, p.Z, p.NR * c, p.NR * sn, p.NZ);
            }
        }
        for (int k = 0; k < profile.Count - 1; k++)
        {
            for (int s = 0; s < segments; s++)
            {
                int a = k * w + s, b = k * w + s + 1, c = (k + 1) * w + s + 1, d = (k + 1) * w + s;
                mesh.Triangle(a, b, c);
                mesh.Triangle(a, c, d);
            }
        }
        return mesh;
    }

    /// <summary>Cylindre vertical (de z0 à z1) au bord du dessus arrondi (biseau), avec son couvercle.</summary>
    public static MeshData Cylinder(double radius, double z0, double z1, double bevel, int segments = 40, double cx = 0, double cy = 0)
    {
        bevel = Math.Min(bevel, Math.Min(radius, z1 - z0) * 0.95);
        var profile = new List<ProfilePoint> { new(radius, z0, 1, 0) };
        if (bevel <= 1e-6)
        {
            profile.Add(new(radius, z1, 1, 0));
            profile.Add(new(radius, z1, 0, 1));
        }
        else
        {
            profile.Add(new(radius, z1 - bevel, 1, 0));
            for (int k = 1; k <= 5; k++)
            {
                double t = k / 5.0 * Math.PI / 2;
                profile.Add(new(radius - bevel + bevel * Math.Cos(t), z1 - bevel + bevel * Math.Sin(t), Math.Cos(t), Math.Sin(t)));
            }
        }
        profile.Add(new(0, z1, 0, 1));
        return Revolve(profile, segments, cx, cy);
    }

    /// <summary>Sphère (centre à la hauteur zc).</summary>
    public static MeshData Sphere(double radius, double zc, int segments = 40, int rings = 20, double cx = 0, double cy = 0)
    {
        var profile = new List<ProfilePoint>();
        for (int k = 0; k <= rings; k++)
        {
            double t = -Math.PI / 2 + Math.PI * k / rings;
            profile.Add(new(radius * Math.Cos(t), zc + radius * Math.Sin(t), Math.Cos(t), Math.Sin(t)));
        }
        return Revolve(profile, segments, cx, cy);
    }

    /// <summary>Disque plat tourné vers l'extérieur.</summary>
    public static MeshData Disc(double radius, double z, int segments = 40, double cx = 0, double cy = 0) =>
        Revolve(new List<ProfilePoint> { new(radius, z, 0, 1), new(0, z, 0, 1) }, segments, cx, cy);

    /// <summary>Creux en forme de cuvette (pour poser le pouce) : légèrement enfoncé au centre.</summary>
    public static MeshData Dish(double radius, double z, double depth, int segments = 40, double cx = 0, double cy = 0)
    {
        var profile = new List<ProfilePoint>();
        for (int k = 0; k <= 6; k++)
        {
            double t = k / 6.0;            // 0 = bord, 1 = centre
            double r = radius * (1 - t);
            double zz = z - depth * Math.Sin(t * Math.PI / 2);
            double slope = depth * Math.Cos(t * Math.PI / 2) * Math.PI / 2 / radius;
            profile.Add(new(r, zz, -slope, 1)); // normale qui penche vers le centre
        }
        return Revolve(profile, segments, cx, cy);
    }

    // =====================================================================
    //  Extrusions (pilule, engrenage)
    // =====================================================================

    /// <summary>Monte un contour 2D (sens anti-horaire) entre z0 et z1, avec un dessus plat.</summary>
    public static MeshData Extrude(IReadOnlyList<(double X, double Y)> outline, double z0, double z1, bool smoothSides,
                                   double cx = 0, double cy = 0)
    {
        var mesh = new MeshData();
        int n = outline.Count;

        // Dessus : éventail depuis le centre.
        int center = mesh.Add(cx, cy, z1, 0, 0, 1);
        int top0 = mesh.Positions.Count;
        foreach (var p in outline) mesh.Add(cx + p.X, cy + p.Y, z1, 0, 0, 1);
        for (int i = 0; i < n; i++) mesh.Triangle(center, top0 + i, top0 + (i + 1) % n);

        // Normale vers l'extérieur de chaque bord.
        var edgeNormals = new (double X, double Y)[n];
        for (int i = 0; i < n; i++)
        {
            var a = outline[i];
            var b = outline[(i + 1) % n];
            edgeNormals[i] = (b.Y - a.Y, -(b.X - a.X));
        }

        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            var a = outline[i];
            var b = outline[j];
            (double X, double Y) na, nb;
            if (smoothSides)
            {
                var prev = edgeNormals[(i - 1 + n) % n];
                var next = edgeNormals[j];
                na = Normalize2(Normalize2(prev).X + Normalize2(edgeNormals[i]).X, Normalize2(prev).Y + Normalize2(edgeNormals[i]).Y);
                nb = Normalize2(Normalize2(edgeNormals[i]).X + Normalize2(next).X, Normalize2(edgeNormals[i]).Y + Normalize2(next).Y);
            }
            else
            {
                na = nb = Normalize2(edgeNormals[i].X, edgeNormals[i].Y);
            }
            int v0 = mesh.Add(cx + a.X, cy + a.Y, z0, na.X, na.Y, 0);
            int v1 = mesh.Add(cx + b.X, cy + b.Y, z0, nb.X, nb.Y, 0);
            int v2 = mesh.Add(cx + b.X, cy + b.Y, z1, nb.X, nb.Y, 0);
            int v3 = mesh.Add(cx + a.X, cy + a.Y, z1, na.X, na.Y, 0);
            mesh.Triangle(v0, v1, v2);
            mesh.Triangle(v0, v2, v3);
        }
        return mesh;
    }

    private static (double X, double Y) Normalize2(double x, double y)
    {
        double len = Math.Sqrt(x * x + y * y);
        return len < 1e-12 ? (0, 0) : (x / len, y / len);
    }

    private static (double X, double Y) Normalize2((double X, double Y) v) => Normalize2(v.X, v.Y);

    /// <summary>Contour d'une « pilule » (rectangle aux bouts ronds), centré, sens anti-horaire.</summary>
    public static List<(double X, double Y)> Stadium(double halfLength, double halfWidth, int segmentsPerEnd = 16)
    {
        var pts = new List<(double X, double Y)>();
        double a = halfLength - halfWidth;
        for (int k = 0; k <= segmentsPerEnd; k++)
        {
            double t = -Math.PI / 2 + Math.PI * k / segmentsPerEnd;
            pts.Add((a + halfWidth * Math.Cos(t), halfWidth * Math.Sin(t)));
        }
        for (int k = 0; k <= segmentsPerEnd; k++)
        {
            double t = Math.PI / 2 + Math.PI * k / segmentsPerEnd;
            pts.Add((-a + halfWidth * Math.Cos(t), halfWidth * Math.Sin(t)));
        }
        return pts;
    }

    /// <summary>Contour d'un engrenage (dents en trapèze), sens anti-horaire.</summary>
    public static List<(double X, double Y)> GearOutline(int teeth, double rootRadius, double tipRadius)
    {
        var pts = new List<(double X, double Y)>();
        double half = Math.PI / teeth;
        for (int k = 0; k < teeth; k++)
        {
            double t0 = 2 * Math.PI * k / teeth;
            foreach (var (r, t) in new[]
                     {
                         (rootRadius, t0 - half * 0.8), (tipRadius, t0 - half * 0.38),
                         (tipRadius, t0 + half * 0.38), (rootRadius, t0 + half * 0.8)
                     })
                pts.Add((r * Math.Cos(t), r * Math.Sin(t)));
        }
        return pts;
    }
}
