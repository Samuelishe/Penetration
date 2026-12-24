namespace Penetration.Vehicle
{
    internal sealed class FireInterlock
    {
        private bool armed;

        public void Disarm() => armed = false;

        public bool Update(bool held, bool pressed)
        {
            if (!held)
            {
                armed = true;
                return false;
            }
            return armed && pressed;
        }
    }
}
