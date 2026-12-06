import { Box } from "@mui/material";
import { useRef } from "react";
import WorldClock from "../WorldClock";
import OnlineUserIndicator from "../OnlineUserIndicator";
import RefreshButton from "../RefreshButton";

interface HomeScreenProps {
  showSeedMap: boolean;
  seed?: string;
}

const HomeScreen = ({ showSeedMap, seed }: HomeScreenProps) => {
  const localMapRef = useRef<HTMLIFrameElement>(null);
  const seedMapRef = useRef<HTMLIFrameElement>(null);
  const seedMapHeaderCrop = 80;

  const refreshIframe = () => {

    if (seedMapRef.current && showSeedMap) {
      const currentSrc = seedMapRef.current.src;
      seedMapRef.current.src = "";
      setTimeout(() => {
        if (seedMapRef.current) {
          seedMapRef.current.src = currentSrc;
        }
      }, 100);
    }

    if (localMapRef.current && !showSeedMap) {
      const currentSrc = localMapRef.current.src;
      localMapRef.current.src = "";
      setTimeout(() => {
        if (localMapRef.current) {
          localMapRef.current.src = currentSrc;
        }
      }, 100);
    }
  };

  return (
    <Box className="w-full h-full p-4">
      <Box className="w-full h-full rounded-lg overflow-hidden border border-gray-700 relative">
        <WorldClock showSeedMap={showSeedMap} />
        <OnlineUserIndicator showSeedMap={showSeedMap} />
        <RefreshButton refreshIframe={refreshIframe} showSeedMap={showSeedMap} />
        <iframe
          style={{ visibility: !showSeedMap ? "visible" : "hidden" }}
          ref={localMapRef}
          src="map/index.html"
          title="Bedrock Server Map - Local"
          className={`w-full h-full border-0 absolute top-0 left-0 ${
            !showSeedMap ? "z-10" : "z-0"
          }`}
          scrolling="no"
          sandbox="allow-same-origin allow-scripts allow-forms allow-popups allow-popups-to-escape-sandbox"
        />
        <iframe
          style={{
            visibility: showSeedMap ? "visible" : "hidden",
            top: showSeedMap ? -seedMapHeaderCrop : 0,
            height: showSeedMap
              ? `calc(100% + ${seedMapHeaderCrop}px)`
              : "100%",
          }}
          ref={seedMapRef}
          // src={`https://mcseedmap.net/1.21.60-Bedrock/${seed}`}
          // 
          src={`https://craftapedia.com/seed-map?seed=${seed}&x=0=0&zoom=0&edition=bedrock`}
          // src ={`https://www.mcseedshare.com/seed-map#seed=${seed}&version=bedrock_26_52&dimension=overworld&x=0&z=0&zoom=1.000`}
          // src={`https://www.seedmap.app/seed/?seed=${seed}&edition=bedrock&dimension=0&centerX=0&centerZ=0`}
          title="Bedrock Server Map - Seed"
          className={`w-full h-full border-0 absolute top-0 left-0 ${
            showSeedMap ? "z-10" : "z-0"
          }`}
          scrolling="no"
          sandbox="allow-same-origin allow-scripts allow-forms allow-popups allow-popups-to-escape-sandbox"
        />
      </Box>
    </Box>
  );
};

export default HomeScreen;
