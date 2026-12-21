using System;
using System.IO;
using UnityEngine;

namespace EpochOfWar.Combat
{
    [Serializable]
    public class FerryProgress
    {
        public int step, attempts, arrows, anchorHp, anchorAmmo, anchorEnergy;
        public bool assisted, lit, visited, rope, helpedFinal, beacon, claimed, finished;
        public int independent, guided;
        public int gold = 90, smoke, preference = -1, roll, resolved, upgraded;
        public bool salve, checkedGear;
        public static string PathName => Path.Combine(Application.isBatchMode ? Application.temporaryCachePath : Application.persistentDataPath, "ferry_steps_v2.json");

        public void Save()
        {
            string temp = PathName + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(this));
            if (File.Exists(PathName)) File.Replace(temp, PathName, null);
            else File.Move(temp, PathName);
        }

        public static FerryProgress Read()
        {
            if (!File.Exists(PathName)) return null;
            try
            {
                var p = JsonUtility.FromJson<FerryProgress>(File.ReadAllText(PathName));
                if (p != null && p.step >= 0 && p.step <= 23 && p.roll >= 0 && p.roll <= 4) return p;
            }
            catch (ArgumentException e) { Debug.LogWarning(e.Message); }
            return null;
        }

        public void Mark()
        {
            if (!assisted) independent |= 1 << step;
            else guided |= 1 << step;
            assisted = false;
        }

        public bool Ignite(bool guards, bool elite, bool landed, bool nearby)
        {
            if (step != 22 || beacon || !guards || !elite || !landed || !nearby) return false;
            beacon = true;
            Mark();
            step = 23;
            return true;
        }

        // 0 smith, 1 trader, 2 event. The remaining stops retain their original order.
        public int Node => roll < 2 ? -1 : roll == 2 ? preference :
            roll == 3 ? (preference == 0 ? 1 : 0) : (preference == 2 ? 1 : 2);
        public bool Roll()
        {
            if (!beacon || preference < 0 || preference > 2 || roll >= 4 || resolved != roll) return false;
            roll++;
            if (Node == 0 || Node == 1) smoke++;
            return true;
        }

        public bool Resolve(bool requisition = false)
        {
            if (!beacon || resolved >= roll) return false;
            switch (Node)
            {
                case -1:
                    if (claimed) return false;
                    claimed = true; gold += 120; smoke += 2; break;
                case 0:
                    if (gold < 60) return false;
                    gold -= 60; upgraded = 1; break;
                case 1:
                    if (gold < 55) return false;
                    gold -= 55; salve = true; break;
                case 2:
                    gold += requisition ? 70 : 0; smoke += requisition ? 1 : -1; break;
            }
            resolved = roll;
            return true;
        }
    }
}
