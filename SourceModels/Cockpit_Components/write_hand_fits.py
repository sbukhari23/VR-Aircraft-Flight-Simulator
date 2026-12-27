"""Collects the eight results of fit_hand.py into Editor/HandFits.cs:  python write_hand_fits.py <folder with fit_*.json> <HandFits.cs>"""
import sys, json, glob
f=lambda x: ("%.5g"%x)+"f"; L=[]
for p in sorted(glob.glob(sys.argv[1]+"/fit_*.json")):
    d=json.load(open(p)); L.append("            new(%s, %s, Hand.%s, new Vector3(%s), new Quaternion(%s), new[] { %s }),"%("true" if d["jet"].startswith("F22") else "false","true" if "Throttle" in d["part"] else "false",d["hand"].capitalize(),", ".join(map(f,d["offset"])),", ".join(map(f,d["rotation"])),", ".join(map(f,d["fingers"]))))
open(sys.argv[2],"w",newline="\n").write("""using System.Linq;
using AeroSimVR.XR;
using UnityEngine;

namespace AeroSimVR.Editor
{
    /// <summary>How each hand lies on each grip: place and turn from the grab point (aircraft axes) and the finger joints.
    /// Written by 02_Models/Cockpit_Components/write_hand_fits.py; fit again when a grip or the glove changes shape.</summary>
    static class HandFits
    {
        public sealed class Fit
        {
            public readonly bool glassCockpit, throttle; public readonly Hand hand; public readonly Vector3 offset; public readonly Quaternion rotation; public readonly float[] fingers;
            public Fit(bool glassCockpit, bool throttle, Hand hand, Vector3 offset, Quaternion rotation, float[] fingers)
            { this.glassCockpit = glassCockpit; this.throttle = throttle; this.hand = hand; this.offset = offset; this.rotation = rotation; this.fingers = fingers; }
        }

        static readonly Fit[] All =
        {
"""+"\n".join(L)+"""
        };

        public static Fit Get(bool glassCockpit, bool throttle, Hand hand) => All.First(f => f.glassCockpit == glassCockpit && f.throttle == throttle && f.hand == hand);
    }
}
""")
