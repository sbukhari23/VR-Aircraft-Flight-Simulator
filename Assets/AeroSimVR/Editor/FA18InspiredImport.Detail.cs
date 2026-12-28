using System.Linq;
using UnityEngine;

namespace AeroSimVR.Editor
{
    // Detail that is seen from the ground (2026-12-24, when the start on foot came in): tyres, hubs, torque links, brake
    // lines, gear doors and the inside of the exhausts. One vertex-coloured mesh per part, so one draw call each. Everything
    // hangs under the leg or nozzle it belongs to: it retracts and breaks off with it.
    public static partial class FA18InspiredImport
    {
        static void AddGroundDetail(GameObject root)
        {
            var rt = root.transform; string id = spec.glassCockpit ? "F22" : "FA18";
            Color rubber = new(.055f, .055f, .06f), steel = new(.62f, .64f, .66f), white = new(.82f, .83f, .82f), dark = new(.10f, .10f, .11f), copper = new(.38f, .26f, .18f), hose = new(.03f, .03f, .03f);
            Color skin = spec.glassCockpit ? new Color(.47f, .49f, .50f) : new Color(.36f, .45f, .55f);

            void Put(string host, PropMesh m, string name)
            {
                var h = rt.GetComponentsInChildren<Transform>(true).First(t => t.name == host);
                var g = new GameObject("Detail_" + host); g.transform.SetPositionAndRotation(rt.position, rt.rotation); g.transform.SetParent(h, true);
                g.AddComponent<MeshFilter>().sharedMesh = GameContent.SaveMesh(m.Build(name), id + "_Detail_" + name);
                var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = GameContent.PropMaterial(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            }

            // Tyre with rounded shoulders around the plain drum of the model, wheel disc with holes and an axle nut on both sides.
            void Wheel(PropMesh m, Vector3 c, float radius, float half)
            {
                float s = .035f, w = half + s;
                m.Lathe(c, Vector3.right, new[] { new Vector2(-w, radius * .60f), new Vector2(-w, radius * .84f), new Vector2(-w + s * .4f, radius * .95f), new Vector2(-half, radius + .004f), new Vector2(half, radius + .004f), new Vector2(w - s * .4f, radius * .95f), new Vector2(w, radius * .84f), new Vector2(w, radius * .60f) }, 32, rubber);
                foreach (float e in new[] { -1f, 1f })
                {
                    var axis = Vector3.right * e;
                    m.Lathe(c, axis, new[] { new Vector2(w, radius * .61f), new Vector2(w - .012f, radius * .57f), new Vector2(w - .024f, radius * .50f), new Vector2(w - .024f, radius * .26f), new Vector2(w + .01f, radius * .20f), new Vector2(w + .02f, 0f) }, 20, steel);
                    for (int i = 0; i < 8; i++) { float a = i * Mathf.PI / 4f; m.Disc(c + axis * (w - .021f) + new Vector3(0, Mathf.Cos(a), Mathf.Sin(a)) * radius * .385f, axis, radius * .062f, 8, dark); }
                }
            }
            // Two hinged arms that keep the wheel straight on its leg, and a brake line beside them.
            void Links(PropMesh m, Vector3 top, Vector3 bottom, float fore)
            {
                Vector3 knee = (top + bottom) * .5f + Vector3.forward * fore;
                m.Rod(top, knee, .022f, 6, steel); m.Rod(knee, bottom, .022f, 6, steel); m.Rod(knee - Vector3.right * .05f, knee + Vector3.right * .05f, .028f, 8, steel);
                Vector3 a = top + new Vector3(.05f, .05f, -fore * .5f), b = bottom + new Vector3(.05f, 0, -fore * .4f), mid = (a + b) * .5f - Vector3.forward * (fore * .35f);
                m.Rod(a, mid, .009f, 5, hose); m.Rod(mid, b, .009f, 5, hose);
            }
            void Door(PropMesh m, Vector3 hinge, float yLength, float zLength, float outward, float thickness = .022f)
            {
                var old = m.at; m.at = Matrix4x4.TRS(hinge, Quaternion.Euler(0, 0, outward), Vector3.one);
                float side = Mathf.Sign(hinge.x);
                foreach (var (top, bottom, part) in new[] { (0f, .62f, 1f), (.62f, 1f, .72f) })                              // the lower edge is shorter
                {
                    m.Box(new Vector3(0, -yLength * bottom, 0), new Vector3(thickness, yLength * (bottom - top), zLength * part), skin);
                    m.Box(new Vector3(-side * thickness * .8f, -yLength * bottom + .02f, 0), new Vector3(thickness * .5f, yLength * (bottom - top) - .02f, zLength * part - .06f), white);
                }
                for (int i = -1; i <= 1; i++) m.Box(new Vector3(-side * thickness * 1.5f, -yLength * .92f, i * zLength * .25f), new Vector3(thickness, yLength * .8f, .03f), white);
                for (int i = -1; i <= 1; i += 2) m.Rod(new Vector3(-side * .02f, -yLength * .45f, i * zLength * .12f), new Vector3(-side * .20f, .06f, i * zLength * .12f), .014f, 6, steel);      // door struts
                m.at = old;
            }

            if (!spec.glassCockpit)
            {
                float z = -spec.noseAxle.x, y = -GearHeight + .305f;
                var n = new PropMesh(); foreach (float s in new[] { -1f, 1f }) { Wheel(n, new Vector3(s * .185f, y, z), .315f, .097f); Door(n, new Vector3(s * .30f, -.62f, z + .04f), .42f, .86f, s * 14f); }
                Links(n, new Vector3(0, -1.03f, z + .06f), new Vector3(0, y + .10f, z + .04f), .16f); Put("Gear_Nose", n, "Gear_Nose");
                foreach (float s in new[] { -1f, 1f })
                {
                    string tag = s < 0 ? "L" : "R"; var c = new Vector3(s * 1.685f, -GearHeight + .41f, -spec.mainAxle.y); var m = new PropMesh(); Wheel(m, c, .422f, .158f);
                    Links(m, new Vector3(s * 1.36f, -1.116f, -1.99f), new Vector3(s * 1.46f, c.y + .02f, -2.13f), .17f); Door(m, new Vector3(s * 1.34f, -.66f, -1.92f), .40f, 1.0f, s * 28f); Put("Gear_Main_" + tag, m, "Gear_Main_" + tag);
                }
            }
            else
            {
                float z = -spec.noseAxle.x; var n = new PropMesh(); Links(n, new Vector3(0, -1.12f, z + .06f), new Vector3(0, -1.72f, z + .05f), .15f); Put("Gear_Nose", n, "Gear_Nose");
                foreach (float s in new[] { -1f, 1f }) { string tag = s < 0 ? "L" : "R"; var m = new PropMesh(); Links(m, new Vector3(s * 1.50f, -1.10f, -3.44f), new Vector3(s * 1.46f, -1.70f, -3.47f), .17f); Put("Gear_Main_" + tag, m, "Gear_Main_" + tag); }
            }

            // Inside the exhaust: last turbine stage, tail cone and the flame holder rings of the afterburner.
            foreach (float s in new[] { -1f, 1f })
            {
                string tag = s < 0 ? "L" : "R"; var c = spec.glassCockpit ? new Vector3(s * .715f, -.11f, -6.60f) : new Vector3(s * .60f, -.19f, -7.62f); float r = spec.glassCockpit ? .30f : .42f; var m = new PropMesh();
                m.Disc(c, Vector3.back, r, 20, dark); m.Lathe(c, Vector3.back, new[] { new Vector2(.01f, r * .42f), new Vector2(.10f, r * .36f), new Vector2(.22f, r * .12f), new Vector2(.24f, 0f) }, 14, copper);
                for (int i = 0; i < 20; i++) { float a = i * Mathf.PI / 10f; var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0); m.Rod(c + d * r * .42f + Vector3.back * .02f, c + d * r * .96f + Vector3.back * .035f, .012f, 4, steel * .55f); }
                foreach (float q in new[] { .58f, .86f }) m.Lathe(c + Vector3.back * .15f, Vector3.back, new[] { new Vector2(0f, r * q), new Vector2(.03f, r * q + .018f), new Vector2(.03f, r * q - .018f), new Vector2(0f, r * q) }, 20, copper);
                Put("Nozzle_" + tag, m, "Nozzle_" + tag);
            }
        }
    }
}
