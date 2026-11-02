using System.Collections.Generic;

namespace DS4MapperTest.MapperUtil
{
    // Touchpad passthrough (JoyShockMapper's TOUCHPAD_MODE = PS_TOUCHPAD, the app's Touchpad Passthrough action):
    // the physical touchpad's first two contacts become the virtual pad's two touch points.
    //
    // JoyShockMapper (main.cpp, bb69784, lines 215 to 222) sends contact 0 and contact 1 of the physical pad as
    // they are, each down or up. Here each contact keeps its virtual slot while it stays down (by its contact
    // id), so when the first finger lifts the second does not jump into the first slot, and a new finger takes
    // the free slot. Coordinates are 0 to 1, x from the left, y from the top (the virtual report's convention);
    // the source's 0-at-the-bottom y is flipped by the caller. A slot whose finger lifted keeps its last
    // position, down = false, as a real pad reports it.
    //
    // Touch clicks are not part of the passthrough: the click is its own input and keeps its own binding
    // (in JoyShockMapper too, PS_PAD_CLICK is a binding, not part of PS_TOUCHPAD).
    internal sealed class VirtualTouchPassthrough
    {
        public struct Contact
        {
            public bool Active;
            public double X;
            public double Y;
            public int Id;
        }

        private Contact first;
        private Contact second;
        private bool offered;
        private bool lastFirstActive;
        private bool lastSecondActive;
        private double lastFirstX, lastFirstY, lastSecondX, lastSecondY;

        // A passthrough action offers its surface's contacts (in the order the source lists them: id, down, x, y).
        // Only the first offer of a poll counts: the virtual pad has one touchpad.
        public void Offer(IReadOnlyList<(int Id, bool Active, double X, double Y)> contacts)
        {
            if (offered) return;
            offered = true;

            Contact nextFirst = new Contact { Id = -1, X = first.X, Y = first.Y };
            Contact nextSecond = new Contact { Id = -1, X = second.X, Y = second.Y };
            List<(int Id, bool Active, double X, double Y)> unplaced = new List<(int, bool, double, double)>();
            foreach ((int Id, bool Active, double X, double Y) contact in contacts ?? new List<(int, bool, double, double)>())
            {
                if (!contact.Active) continue;
                if (first.Active && contact.Id == first.Id && nextFirst.Id < 0)
                {
                    nextFirst = new Contact { Active = true, Id = contact.Id, X = Clamp(contact.X), Y = Clamp(contact.Y) };
                }
                else if (second.Active && contact.Id == second.Id && nextSecond.Id < 0)
                {
                    nextSecond = new Contact { Active = true, Id = contact.Id, X = Clamp(contact.X), Y = Clamp(contact.Y) };
                }
                else
                {
                    unplaced.Add(contact);
                }
            }

            foreach ((int Id, bool Active, double X, double Y) contact in unplaced)
            {
                if (!nextFirst.Active)
                {
                    nextFirst = new Contact { Active = true, Id = contact.Id, X = Clamp(contact.X), Y = Clamp(contact.Y) };
                }
                else if (!nextSecond.Active)
                {
                    nextSecond = new Contact { Active = true, Id = contact.Id, X = Clamp(contact.X), Y = Clamp(contact.Y) };
                }
            }

            first = nextFirst;
            second = nextSecond;
        }

        // The touch state for this poll. False when there is nothing to send: no passthrough this poll and none
        // the last poll either. 'changed' is true when a contact went down, lifted or moved.
        public bool EndFrame(out Contact firstContact, out Contact secondContact, out bool changed)
        {
            if (!offered)
            {
                // No passthrough this poll (another action, a layer or profile change): lift whatever was down.
                first.Active = false;
                second.Active = false;
            }

            offered = false;
            firstContact = first;
            secondContact = second;
            changed = first.Active != lastFirstActive || second.Active != lastSecondActive ||
                (first.Active && (first.X != lastFirstX || first.Y != lastFirstY)) ||
                (second.Active && (second.X != lastSecondX || second.Y != lastSecondY));
            bool send = changed || first.Active || second.Active;
            lastFirstActive = first.Active;
            lastSecondActive = second.Active;
            lastFirstX = first.X;
            lastFirstY = first.Y;
            lastSecondX = second.X;
            lastSecondY = second.Y;
            return send;
        }

        public void Reset()
        {
            first = default;
            second = default;
            offered = false;
            lastFirstActive = lastSecondActive = false;
        }

        private static double Clamp(double value) => value < 0.0 ? 0.0 : value > 1.0 ? 1.0 : value;
    }
}
