// DualArrow - oculta / restaura la flecha blanca de Windows.
// Mientras DualArrow está activo con 2 o más personas, cada una ve SOLO su flecha de color.
// Al pausar, cerrar, o si hay un error, la flecha de Windows vuelve sola.
using System;

namespace DualArrow
{
    internal static class SystemCursor
    {
        // Todos los cursores del sistema: flecha, texto, espera, cruz, manito, flechas de tamaño, etc.
        private static readonly uint[] Ids =
        {
            32512, 32513, 32514, 32515, 32516, 32642, 32643, 32644,
            32645, 32646, 32648, 32649, 32650, 32651, 32671, 32672
        };

        private static bool hidden;
        public static bool EverHidden; // si alguna vez la ocultamos en esta sesión

        public static bool Hidden
        {
            get { return hidden; }
        }

        public static void Hide()
        {
            if (hidden) return;
            byte[] andMask = new byte[32 * 4];
            byte[] xorMask = new byte[32 * 4];
            for (int i = 0; i < andMask.Length; i++) andMask[i] = 0xFF; // 100% transparente
            IntPtr blank = Native.CreateCursor(IntPtr.Zero, 0, 0, 32, 32, andMask, xorMask);
            if (blank == IntPtr.Zero) return;
            bool any = false;
            foreach (uint id in Ids)
            {
                IntPtr copy = Native.CopyIcon(blank); // SetSystemCursor se "come" la copia
                if (copy != IntPtr.Zero && Native.SetSystemCursor(copy, id)) any = true;
            }
            Native.DestroyCursor(blank);
            if (any) { hidden = true; EverHidden = true; } // si Windows no la dejó ocultar (pantalla de bloqueo), se reintenta
        }

        // Vuelve a cargar los cursores normales de Windows (siempre es seguro llamarlo).
        // Si Windows no lo acepta en ese momento, queda marcado como oculto para reintentar.
        public static bool Restore()
        {
            bool ok = false;
            try
            {
                ok = Native.SystemParametersInfo(Native.SPI_SETCURSORS, 0, IntPtr.Zero, 0);
            }
            catch { }
            if (ok) hidden = false;
            return ok;
        }
    }
}
